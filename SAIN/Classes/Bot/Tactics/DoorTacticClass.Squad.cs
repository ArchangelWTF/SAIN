using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.Ballistics;
using EFT.Interactive;
using EFT.InventoryLogic;
using SAIN.Components;
using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.GlobalSettings;
using SAIN.Preset.Shared.GlobalSettings.Categories.General;
using SAIN.Preset.Shared.Models.Preset.Personalities;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.Classes.Mover;
using SAIN.SAINComponent.Classes.WeaponFunction;
using UnityEngine;
using UnityEngine.AI;

namespace SAIN.SAINComponent.Classes.Tactics;

public partial class DoorTacticClass
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<GameWorld, DoorReservationGroups> _boards = new();
    private DoorReservations _board;
    private DoorReservations.Lease _lease;
    private DoorReservations _busyBoard;
    private int _busyDoor;
    private string _busyOwner;
    private float _busyUntil;
    private float _nextRenew;
    private float _nextSquadCheckTime;

    internal bool DoorReservedByAnother(int linkId)
    {
        return DoorClaimedByOther(linkId, out _);
    }

    private DoorReservations CurrentBoard()
    {
        var world = Singleton<GameWorld>.Instance;
        return world == null
            ? null
            : _boards.GetValue(world, static _ => new DoorReservationGroups()).For((object)Bot.Squad?.SquadInfo ?? Bot);
    }

    internal bool RenewReservation(DoorReservations board, DoorReservations.Lease lease, float now)
    {
        return ReferenceEquals(board, CurrentBoard()) && board != null && board.Renew(lease, now, Settings.ReservationDuration);
    }

    internal float ReservationRenewInterval
    {
        get { return Mathf.Min(Settings.ReservationRenewInterval, Settings.ReservationDuration * .5f); }
    }

    internal bool ClaimEntry(int linkId, float deadline, bool prepared, out DoorReservations board, out DoorReservations.Lease lease)
    {
        lease = null;
        board = null;
        if (!Settings.ReservationsEnabled)
        {
            return true;
        }

        board = CurrentBoard();
        if (board == null || DoorClaimedByOther(linkId, out _, true))
        {
            return false;
        }

        if (prepared && _lease?.Door == linkId && ReferenceEquals(board.Current(linkId, Time.time), _lease))
        {
            lease = _lease;
            return true;
        }

        return !Active && board.TryAcquire(linkId, Bot.ProfileId, Time.time, deadline, Settings.ReservationDuration, out lease);
    }

    private bool DoorClaimedByOther(int doorId, out string holder, bool selection = false)
    {
        holder = null;
        if (!Settings.ReservationsEnabled)
        {
            return false;
        }

        var board = CurrentBoard();
        float now = Time.time;
        if (selection && board != null && ReferenceEquals(board, _busyBoard) && _busyDoor == doorId && now < _busyUntil)
        {
            holder = _busyOwner;
            return true;
        }

        var current = board?.Current(doorId, now);
        if (current == null || ReferenceEquals(current, _lease))
        {
            return false;
        }

        holder = current.Owner;
        if (selection)
        {
            _busyBoard = board;
            _busyOwner = holder;
            _busyDoor = doorId;
            _busyUntil = now + Settings.ReservationBusyRetry;
            Record("reservation.refused", doorId: doorId);
        }

        return true;
    }

    private bool TryClaim(int doorId, float now)
    {
        if (!Settings.ReservationsEnabled)
        {
            return true;
        }

        _board = CurrentBoard();
        if (
            _board == null
            || !_board.TryAcquire(doorId, Bot.ProfileId, now, now + SESSION_MAX_TIME, Settings.ReservationDuration, out _lease)
        )
        {
            return false;
        }

        _nextRenew = now;
        Record("reservation.acquired");
        return true;
    }

    /// <summary>
    /// Things that make a solo door tactic wrong when more than one player is involved:
    ///  - a teammate is inside the room / on the enemy's side of the door (never close it on them),
    ///  - a teammate is right at the door, i.e. pushing through it anyway,
    ///  - another known enemy is on OUR side of the door (someone flanking while we stare at the door).
    /// </summary>
    private bool SquadOrFlankProblem(
        Vector3 doorCenter,
        Vector3 botSide,
        Enemy goalEnemy,
        out string reason,
        bool flankOnly,
        HashSet<string> ignoreMates
    )
    {
        var members = flankOnly ? null : Bot.Squad.Members;
        if (members != null)
        {
            foreach (var member in members.Values)
            {
                if (member == null || ReferenceEquals(member, Bot) || member.IsDead)
                {
                    continue;
                }

                if (
                    ignoreMates != null
                    && ignoreMates.Contains(member.ProfileId)
                    && member.DoorTactic?.HasSupportExemption(ignoreMates) == true
                )
                {
                    continue;
                }

                Vector3 toMate = member.Position - doorCenter;
                toMate.y = 0f;
                float dist = toMate.magnitude;
                if (dist < 2.5f)
                {
                    reason = $"teammatePushingDoor({member.name})";
                    return true;
                }

                if (dist < Settings.ApproachContactDistance && Vector3.Dot(toMate, botSide) < -0.3f)
                {
                    reason = $"teammateInsideRoom({member.name})";
                    return true;
                }
            }
        }

        var enemies = Bot.EnemyController.KnownEnemies;
        for (int i = 0; i < enemies.Count; i++)
        {
            Enemy other = enemies[i];
            if (other == null || ReferenceEquals(other, goalEnemy))
            {
                continue;
            }

            if (!other.IsVisible && other.TimeSinceLastKnownUpdated > 5f)
            {
                continue;
            }

            Vector3? known = other.KnownPlaces.LastKnownPosition;
            if (known == null)
            {
                continue;
            }

            Vector3 toOther = known.Value - doorCenter;
            toOther.y = 0f;
            if (toOther.magnitude < 15f && Vector3.Dot(toOther, botSide) > 0f)
            {
                reason = $"otherEnemyOnOurSide({other.EnemyName}, {toOther.magnitude:0}m)";
                return true;
            }
        }

        reason = string.Empty;
        return false;
    }

    // ---------------------------------------------------------------- third party

    private int _resumeDoorId = -1;
    private string _resumeEnemyId;
    private string _resumeReason;
    private float _resumeUntil;

    private static bool IsThirdPartyResult(string result)
    {
        return result.StartsWith("underFire")
            || result.StartsWith("otherEnemyActive")
            || result.StartsWith("otherEnemyOnOurSide")
            || result.StartsWith("closeGunfire")
            || result.StartsWith("goalEnemyChanged");
    }

    /// <summary>
    /// 2026-09-27 field report: once the room enemy was the target, the bot kept working the door until a third party
    /// actually shot it. Now any other known enemy that is visible, or was heard within 25m in the last 3s, drops the
    /// door (and blocks starting / resuming one) so SAIN's normal decisions deal with them.
    /// </summary>
    private bool OtherEnemyActive(Enemy goal, Vector3 doorCenter, Vector3 botSide, out string what)
    {
        what = string.Empty;
        var enemies = Bot.EnemyController.KnownEnemies;
        for (int i = 0; i < enemies.Count; i++)
        {
            Enemy other = enemies[i];
            if (other == null || ReferenceEquals(other, goal))
            {
                continue;
            }

            if (other.IsVisible)
            {
                what = $"{other.EnemyName} visible";
                return true;
            }

            var hearing = other.KnownPlaces.LastHeardPlace;
            if (
                hearing != null
                && hearing.TimeSincePositionUpdated >= 0f
                && hearing.TimeSincePositionUpdated <= Settings.ThirdPartySoundAge
            )
            {
                Vector3 heardAt = hearing.Position;
                if (
                    Vector3.Dot(heardAt - doorCenter, botSide) < -0.3f
                    && HorizontalDistance(heardAt, doorCenter) < Settings.ApproachContactDistance + 4f
                )
                {
                    continue;
                }

                float dist = Vector3.Distance(heardAt, Bot.Position);
                if (Settings.ThirdPartySoundDistance > 0f && dist <= Settings.ThirdPartySoundDistance)
                {
                    if (
                        !other.IsVisible
                        && (Bot.Memory.Location.IsIndoors && Mathf.Abs(heardAt.y - Bot.Position.y) >= 2.5f)
                        && hearing.SoundType != SAINSoundType.Shot
                        && hearing.SoundType != SAINSoundType.SuppressedShot
                    )
                    {
                        Record("door.thirdParty.otherFloorIgnored");
                        continue;
                    }

                    what = $"{other.EnemyName} heard ({hearing.SoundType}) {dist:0}m away";
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Someone other than the room enemy was heard shooting close by (any side of the door).
    /// </summary>
    private bool CloseThirdPartyGunfire(Enemy goal, out string what)
    {
        what = string.Empty;
        float maxDist = Settings.CloseGunfireDistance;
        if (maxDist <= 0f)
        {
            return false;
        }

        var enemies = Bot.EnemyController.KnownEnemies;
        for (int i = 0; i < enemies.Count; i++)
        {
            Enemy other = enemies[i];
            if (other == null || ReferenceEquals(other, goal))
            {
                continue;
            }

            var hearing = other.KnownPlaces.LastHeardPlace;
            if (hearing == null || hearing.TimeSincePositionUpdated < 0f || hearing.TimeSincePositionUpdated > Settings.CloseGunfireAge)
            {
                continue;
            }

            if (hearing.SoundType != SAINSoundType.Shot && hearing.SoundType != SAINSoundType.SuppressedShot)
            {
                continue;
            }

            float dist = Vector3.Distance(hearing.Position, Bot.Position);
            if (dist <= maxDist)
            {
                what = $"third party {other.EnemyName} shooting {dist:0}m away";
                return true;
            }
        }

        return false;
    }

    // ---------------------------------------------------------------- listening

    /// <summary>
    /// Only personal, recent sounds on this floor can interrupt a door animation.
    /// </summary>
    private bool EnemyComingOut(Session s, out string what)
    {
        what = string.Empty;
        var settings = Settings;
        if (!settings.EmergencyInterruptions)
        {
            return false;
        }

        var enemies = Bot.EnemyController.KnownEnemies;
        for (int i = 0; i < enemies.Count && i < 32; i++)
        {
            Enemy enemy = enemies[i];
            var hearing = enemy?.KnownPlaces.LastHeardPlace;
            if (hearing == null || !enemy.EnemyKnown || Mathf.Abs(hearing.Position.y - s.Center.y) > 2f)
            {
                continue;
            }

            float distance = Vector3.Distance(hearing.Position, s.Center);
            if (
                hearing.SoundType
                    is SAINSoundType.Sprint
                        or SAINSoundType.Jump
                        or SAINSoundType.Land
                        or SAINSoundType.Door
                        or SAINSoundType.DoorBreach
                && DoorRecoveryWindow.PersonalCue(
                    enemy.Heard,
                    hearing.TimeSincePositionUpdated,
                    distance,
                    settings.EmergencySoundAge,
                    settings.EmergencySoundDoorDistance
                )
            )
            {
                what = $"{hearing.SoundType} from {enemy.EnemyName} {distance:0.0}m from the door";
                return true;
            }
        }

        return false;
    }

    // ---------------------------------------------------------------- emergency retreat

    private float _emergencyWindowUntil;
    private DoorRecoveryWindow _retreat;
    private int _emergencyDoorId = -1;

    private void ObserveHandsWindow(float duration)
    {
        _emergencyDoorId = _session?.Door.Id ?? -1;
        _emergencyWindowUntil = Time.time + duration;
    }

    /// <summary>
    /// Owns the animation handoff only while the native item has not recovered or is stabilizing.
    /// </summary>
    public bool ShallEmergencyRetreat(Enemy enemy, out string reason)
    {
        float time = Time.time;
        if (_recovery == null && _emergencyWindowUntil <= time)
        {
            reason = string.Empty;
            return false;
        }

        if (!Settings.EmergencyInterruptions)
        {
            ReleaseRecovery();
            _emergencyWindowUntil = 0f;
            reason = string.Empty;
            return false;
        }

        bool ready = HasReadyWeapon;
        if (_recovery != null && _retreat.Waiting(time, ready) && ReferenceEquals(enemy, _recovery.Enemy))
        {
            reason = "emergencyAnimationRecovery";
            return PlanRecovery();
        }

        if (_recovery != null)
        {
            ReleaseRecovery();
        }

        if (_emergencyWindowUntil <= time || enemy == null || ready)
        {
            reason = string.Empty;
            return false;
        }

        var seen = enemy.KnownPlaces.LastSeenPlace;
        if (
            seen == null
            || !enemy.EnemyKnown
            || !DoorRecoveryWindow.PersonalCue(
                enemy.IsVisible,
                seen.TimeSincePositionUpdated,
                Vector3.Distance(seen.Position, Bot.Position),
                .5f,
                Settings.EmergencyRetreatDistance
            )
            || BotOwner.WeaponManager?.Grenades?.ThrowindNow == true
            || Bot.Grenade.GrenadeReactionClass.TryGetOwnProjectile(out _)
        )
        {
            reason = string.Empty;
            return false;
        }

        _emergencyWindowUntil = 0f;
        _retreat = new DoorRecoveryWindow(time, Settings.EmergencyDuration, Settings.EmergencyStabilization);
        _recovery = new RecoveryMove
        {
            Enemy = enemy,
            Origin = Bot.Position,
            Contact = seen.Position,
        };
        Record("emergencyRetreat.start", doorId: _emergencyDoorId);
        CancelFakeHeal("emergencyRetreat");
        ForceRestoreWeapon();
        End("emergencyRetreat");
        reason = "emergencyRetreatStart";
        return PlanRecovery();
    }

    // ---------------------------------------------------------------- lifecycle
}
