using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.Classes.Tactics.Contact;
using UnityEngine;
using UnityEngine.AI;

namespace SAIN.SAINComponent.Classes.Decision;

public partial class EnemyDecisionClass
{
    private static readonly float[] _exitAngles = { 0, 40, -40, 70, -70 };
    private Enemy _withdrawingFrom;
    private Vector3 _threat;
    private Vector3 _lastProgress;
    private NavMeshPath _escape;
    private float _startRange;
    private float _progressAt;
    private float _nextRoute;
    private float _nextDryCheck;
    private float _releasedAt = -100f;
    private int _direction;
    private string _passed;

    internal bool HandedBack
    {
        get { return Time.time - _releasedAt < 2f && Bot.GoalEnemy == null; }
    }

    private System.Collections.Generic.Dictionary<string, RemoteReport> _reports;

    internal bool IgnoreReport(string id, Vector3 contact)
    {
        if (id == null)
        {
            return false;
        }
        float now = Time.time;
        float rangeSquared = (contact - Bot.Position).sqrMagnitude;
        bool danger = BotOwner.Memory.IsUnderFire || Bot.Suppression.IsSuppressed;
        if (Bot.Info.Profile.IsPMC)
        {
            if (rangeSquared > 75 * 75 && !danger)
            {
                _reports ??= new();
                _reports.TryGetValue(id, out var report);
                bool repeat = report.Duplicate(now, rangeSquared, contact.x, contact.y, contact.z, false);
                _reports[id] = report;
                if (repeat)
                {
                    return true;
                }
            }
            else
            {
                _reports?.Remove(id);
            }
        }
        return _passed == id && now - _releasedAt < 12f && !danger && rangeSquared > 100f;
    }

    private bool TryDryWithdrawal(Enemy enemy)
    {
        if (
            !GlobalSettings.General.TacticalEnvironment.AvoidConflicts
            || enemy.IsZombie
            || Bot.Decision.CurrentSelfDecision != ESelfActionType.None
            || Bot.Decision.CurrentSquadDecision != ESquadDecision.None
            || ImmediateDanger(enemy)
            || enemy.IsVisible
            || !enemy.LastKnownPosition.HasValue
        )
        {
            return false;
        }
        if (!_withdrawal.Active(Time.time))
        {
            if (Time.time < _nextDryCheck || enemy.TimeSinceLastKnownUpdated < 4f)
            {
                return false;
            }
            _nextDryCheck = Time.time + 2;
            if (!LeavingRaid && !LowUsableAmmunition(Bot, 1))
            {
                return false;
            }
            _withdrawal.Begin(Time.time, "empty", 20f);
        }
        _avoiding = enemy;
        return true;
    }

    private static float Range(Vector3 a, Vector3 b)
    {
        a.y = b.y;
        return Vector3.Distance(a, b);
    }

    internal void StopWithdrawalRoute()
    {
        if (_escape != null)
        {
            Bot.Mover.CancelTacticalRoute(_escape);
        }
        _escape = null;
        _withdrawingFrom = null;
    }

    // One bounded path query per poll. Neither a nearby cover nor an accepted path
    // counts as distance gained. Preserve normal cover behavior if no route works.
    internal bool MoveAway(Enemy e)
    {
        if (
            e == null
            || !WithholdShot(e)
            || Bot.Decision.CurrentCombatDecision != ECombatDecision.SeekCover
            || e.LastKnownPosition is not Vector3 known
            || Bot.DoorOpener.ProtectEntryPath
            || BotOwner.WeaponManager.Reload.Reloading
            || BotOwner.Medecine.Using
        )
        {
            // An interrupting self action can finish while the same withdrawal is still active.
            // Keep the original range instead of requiring another eight metres after each pause.
            if (e != null && _withdrawingFrom == e && _withdrawal.Active(Time.time) && !ImmediateDanger(e))
            {
                if (_escape != null)
                {
                    Bot.Mover.CancelTacticalRoute(_escape);
                }
                _escape = null;
            }
            else
            {
                StopWithdrawalRoute();
            }
            return false;
        }
        float now = Time.time;
        Vector3 here = Bot.Position;
        if (_withdrawingFrom != e || Range(known, _threat) > 5)
        {
            StopWithdrawalRoute();
            _withdrawingFrom = e;
            _threat = known;
            _startRange = Range(here, _threat);
            _nextRoute = now;
            _direction = 0;
        }
        float distance = Range(here, _threat);
        if (_escape != null)
        {
            if (Range(here, _lastProgress) > .6f)
            {
                _lastProgress = here;
                _progressAt = now;
            }
            if (Bot.Mover.FindTacticalRoute(_escape) != null && now - _progressAt < 2f && distance < Mathf.Max(14, _startRange + 12))
            {
                return true;
            }
            Bot.Mover.CancelTacticalRoute(_escape);
            _escape = null;
        }
        if (now < _nextRoute || distance >= Mathf.Max(12, _startRange + 8) && !e.IsVisible)
        {
            return false;
        }
        _nextRoute = now + .35f;
        Vector3 away = here - known;
        away.y = 0;
        if (away.sqrMagnitude < .01f)
        {
            return false;
        }
        int probe = _direction++ % (_exitAngles.Length * 2);
        var ray = Quaternion.Euler(0, _exitAngles[probe % _exitAngles.Length], 0) * away.normalized;
        var end = here + ray * (probe < _exitAngles.Length ? 13 : 6);
        if (!Bot.Mover.CanGoToPoint(end, out var path, true, 1.5f))
        {
            return false;
        }
        var corners = path.corners;
        if (corners.Length < 2 || Range(corners[corners.Length - 1], _threat) < distance + 2f)
        {
            return false;
        }
        float length = 0;
        for (int i = 1; i < corners.Length; ++i)
        {
            length += Vector3.Distance(corners[i - 1], corners[i]);
            if (length > 25f || Range(corners[i], _threat) < distance - 1f)
            {
                return false;
            }
        }
        if (!Bot.Mover.WalkToPointByWay(path, checkSameWay: false))
        {
            return false;
        }
        _lastProgress = here;
        _progressAt = now;
        _escape = path;
        Bot.Mover.SetTargetMoveSpeed(1f);
        Bot.DiagnosticJournal?.Detail(
            Bot,
            "A14",
            "leaving area",
            new
            {
                startRange = _startRange,
                distance,
                length,
            },
            e.EnemyProfileId
        );
        return true;
    }

    internal bool LeaveQuietly(Enemy e)
    {
        if (e == null || e.IsVisible || e.LastKnownPosition is not Vector3 known)
        {
            return false;
        }
        var places = e.KnownPlaces;
        bool shared = places.LastKnownPlace == places.LastSquadSeenPlace || places.LastKnownPlace == places.LastSquadHeardPlace;
        bool expiredReport = shared && e.TimeSinceLastKnownUpdated >= 8f;
        if (e != _avoiding && !expiredReport && BotOwner.WeaponManager?.HaveBullets != false)
        {
            return false;
        }
        if (ImmediateDanger(e) || !TacticalRoleScope.Supports(Bot) || !TacticalIntegration.Allows(Bot))
        {
            return false;
        }
        float quiet = Mathf.Min(e.Seen ? e.TimeSinceSeen : float.MaxValue, e.Heard ? e.TimeSinceHeard : float.MaxValue);
        float distance = Range(Bot.Position, known);
        bool personal =
            e.KnownPlaces.LastKnownPlace == e.KnownPlaces.LastSeenPlace || e.KnownPlaces.LastKnownPlace == e.KnownPlaces.LastHeardPlace;
        if (personal)
        {
            quiet = Mathf.Min(quiet, e.TimeSinceLastKnownUpdated);
        }
        // The squad may have split after receiving a legitimate local report. Do not let a
        // stale second-hand place keep an isolated member searching for the whole memory window.
        bool remote = expiredReport && ContactHandoff.RemoteReportExpired(distance, e.TimeSinceLastKnownUpdated, quiet);
        if (!remote && !GlobalSettings.General.TacticalEnvironment.AvoidConflicts)
        {
            return false;
        }
        bool stale =
            distance > 75
            && quiet > 12
            && e.TimeSinceLastKnownUpdated > 12
            && BotOwner.WeaponManager?.HaveBullets == false
            && !BotOwner.WeaponManager.Reload.Reloading;
        if (!stale && !remote)
        {
            if (!WithholdShot(e))
            {
                return false;
            }
            bool retreat = Bot.Decision.CurrentCombatDecision == ECombatDecision.SeekCover;
            if (retreat && _withdrawingFrom != e || !ContactHandoff.Safe(retreat, quiet, false, _startRange, distance))
            {
                return false;
            }
        }
        _passed = e.EnemyProfileId;
        _releasedAt = Time.time;
        if (e == _avoiding)
        {
            StopWithdrawalRoute();
            _withdrawal.Finish();
            if (_encounters.TryGetValue(e, out var choice))
            {
                choice.Stop();
            }
            _avoiding = null;
        }
        Bot.DiagnosticJournal?.Detail(
            Bot,
            "A14",
            "contact released",
            new
            {
                distance,
                quiet,
                stale,
                remote,
            },
            _passed
        );
        return true;
    }
}
