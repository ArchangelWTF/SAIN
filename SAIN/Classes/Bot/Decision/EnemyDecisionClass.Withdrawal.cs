using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.Classes.Tactics.Contact;
using UnityEngine;
using UnityEngine.AI;

namespace SAIN.SAINComponent.Classes.Decision;

public partial class EnemyDecisionClass
{
    private static readonly float[] ExitAngles = { 0, 40, -40, 70, -70 };
    private Enemy withdrawingFrom;
    private Vector3 threat;
    private Vector3 lastProgress;
    private NavMeshPath escape;
    private float startRange;
    private float progressAt;
    private float nextRoute;
    private float nextDryCheck;
    private float releasedAt = -100f;
    private int direction;
    private string passed;

    internal bool HandedBack
    {
        get { return Time.time - releasedAt < 2f && Bot.GoalEnemy == null; }
    }

    private System.Collections.Generic.Dictionary<string, RemoteReport> reports;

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
                reports ??= new();
                reports.TryGetValue(id, out var report);
                bool repeat = report.Duplicate(now, rangeSquared, contact.x, contact.y, contact.z, false);
                reports[id] = report;
                if (repeat)
                {
                    return true;
                }
            }
            else
            {
                reports?.Remove(id);
            }
        }
        return passed == id && now - releasedAt < 12f && !danger && rangeSquared > 100f;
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
        if (!withdrawal.Active(Time.time))
        {
            if (Time.time < nextDryCheck || enemy.TimeSinceLastKnownUpdated < 4f)
            {
                return false;
            }
            nextDryCheck = Time.time + 2;
            if (!LeavingRaid && !LowUsableAmmunition(Bot, 1))
            {
                return false;
            }
            withdrawal.Begin(Time.time, "empty", 20f);
        }
        avoiding = enemy;
        return true;
    }

    private static float Range(Vector3 a, Vector3 b)
    {
        a.y = b.y;
        return Vector3.Distance(a, b);
    }

    internal void StopWithdrawalRoute()
    {
        if (escape != null)
        {
            Bot.Mover.CancelTacticalRoute(escape);
        }
        escape = null;
        withdrawingFrom = null;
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
            if (e != null && withdrawingFrom == e && withdrawal.Active(Time.time) && !ImmediateDanger(e))
            {
                if (escape != null)
                {
                    Bot.Mover.CancelTacticalRoute(escape);
                }
                escape = null;
            }
            else
            {
                StopWithdrawalRoute();
            }
            return false;
        }
        float now = Time.time;
        Vector3 here = Bot.Position;
        if (withdrawingFrom != e || Range(known, threat) > 5)
        {
            StopWithdrawalRoute();
            withdrawingFrom = e;
            threat = known;
            startRange = Range(here, threat);
            nextRoute = now;
            direction = 0;
        }
        float distance = Range(here, threat);
        if (escape != null)
        {
            if (Range(here, lastProgress) > .6f)
            {
                lastProgress = here;
                progressAt = now;
            }
            if (Bot.Mover.FindTacticalRoute(escape) != null && now - progressAt < 2f && distance < Mathf.Max(14, startRange + 12))
            {
                return true;
            }
            Bot.Mover.CancelTacticalRoute(escape);
            escape = null;
        }
        if (now < nextRoute || distance >= Mathf.Max(12, startRange + 8) && !e.IsVisible)
        {
            return false;
        }
        nextRoute = now + .35f;
        Vector3 away = here - known;
        away.y = 0;
        if (away.sqrMagnitude < .01f)
        {
            return false;
        }
        int probe = direction++ % (ExitAngles.Length * 2);
        var ray = Quaternion.Euler(0, ExitAngles[probe % ExitAngles.Length], 0) * away.normalized;
        var end = here + ray * (probe < ExitAngles.Length ? 13 : 6);
        if (!Bot.Mover.CanGoToPoint(end, out var path, true, 1.5f))
        {
            return false;
        }
        var corners = path.corners;
        if (corners.Length < 2 || Range(corners[corners.Length - 1], threat) < distance + 2f)
        {
            return false;
        }
        float length = 0;
        for (int i = 1; i < corners.Length; ++i)
        {
            length += Vector3.Distance(corners[i - 1], corners[i]);
            if (length > 25f || Range(corners[i], threat) < distance - 1f)
            {
                return false;
            }
        }
        if (!Bot.Mover.WalkToPointByWay(path, checkSameWay: false))
        {
            return false;
        }
        lastProgress = here;
        progressAt = now;
        escape = path;
        Bot.Mover.SetTargetMoveSpeed(1f);
        Bot.DiagnosticJournal?.Detail(
            Bot,
            "A14",
            "leaving area",
            new
            {
                startRange,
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
        if (e != avoiding && !expiredReport && BotOwner.WeaponManager?.HaveBullets != false)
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
            if (retreat && withdrawingFrom != e || !ContactHandoff.Safe(retreat, quiet, false, startRange, distance))
            {
                return false;
            }
        }
        passed = e.EnemyProfileId;
        releasedAt = Time.time;
        if (e == avoiding)
        {
            StopWithdrawalRoute();
            withdrawal.Finish();
            if (encounters.TryGetValue(e, out var choice))
            {
                choice.Stop();
            }
            avoiding = null;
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
            passed
        );
        return true;
    }
}
