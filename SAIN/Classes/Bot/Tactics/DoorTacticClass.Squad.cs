using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using EFT.Ballistics;
using EFT.InventoryLogic;
using SAIN.Components;
using SAIN.Models.Enums;
using SAIN.Preset.Shared.GlobalSettings;
using SAIN.Preset.Shared.GlobalSettings.Categories.General;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.Models.Preset.Personalities;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.Classes.Mover;
using SAIN.SAINComponent.Classes.WeaponFunction;
using UnityEngine;
using UnityEngine.AI;

namespace SAIN.SAINComponent.Classes.Tactics;

public partial class DoorTacticClass
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<GameWorld, DoorReservations> Boards = new();
    private DoorReservations _board;
    private DoorReservations.Lease _lease;
    private float _nextRenew;
    private float _nextSquadCheckTime;

    internal bool DoorReservedByAnother(int linkId) => DoorClaimedByOther(linkId, out _);

    internal bool ClaimEntry(int linkId, float deadline, bool prepared, out DoorReservations board, out DoorReservations.Lease lease)
    {
        lease = null;
        bool busy = DoorClaimedByOther(linkId, out _);
        board = _board;
        if (busy || board == null) return false;
        if (prepared && _lease?.Door == linkId && ReferenceEquals(board.Current(linkId, Time.time), _lease))
        {
            lease = _lease;
            return true;
        }
        return !Active && board.TryAcquire(linkId, Bot.ProfileId, Time.time, deadline, Settings.ReservationDuration, out lease);
    }

    private bool DoorClaimedByOther(int doorId, out string holder)
    {
        var world = Singleton<GameWorld>.Instance;
        _board = world != null ? Boards.GetOrCreateValue(world) : null;
        var current = _board?.Current(doorId, Time.time);
        holder = current?.Owner;
        return current != null && !ReferenceEquals(current, _lease);
    }

    private bool TryClaim(int doorId, float now)
    {
        if (_board == null || !_board.TryAcquire(doorId, Bot.ProfileId, now, now + SESSION_MAX_TIME, Settings.ReservationDuration, out _lease))
            return false;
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
                if (ignoreMates != null && ignoreMates.Contains(member.ProfileId))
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
                if (dist < MAX_ENEMY_DOOR_DIST && Vector3.Dot(toMate, botSide) < -0.3f)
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

    // ---------------------------------------------------------------- squad roles

    private sealed class RoleAssignment
    {
        public EPlan Role;
        public BotComponent Leader;
        public string EnemyProfileId;
        public DoorDataStruct Door;
        public Vector3 Center;
        public Vector3 BotSide;
        public Vector3 Point;
        public Vector3 Look;
        public float Until;
    }

    private RoleAssignment _pendingRole;

    /// <summary>
    /// Leader side: the nearest teammate who knows the same enemy gets Overwatch (cross angle on the
    /// door from the other edge, 5.5-7m back so a door grenade doesn't get cancelled), the next one
    /// gets Rear Guard (holds where it is and watches away from the door). Assignments expire in 3s if
    /// the teammate's own decision loop doesn't pick them up.
    /// </summary>
    private void AssignSquadRoles(Session leader, DoorGeometry geo)
    {
        var members = Bot.Squad.Members;
        if (members == null || members.Count <= 1)
        {
            Record("door.role.solo");
            return;
        }
        string enemyId = leader.Enemy.EnemyProfileId;
        List<BotComponent> candidates = FindRoleCandidates(geo, enemyId);
        if (candidates.Count == 0)
        {
            if (LogOn) Log($"{Who()} squad roles: no teammate near the door who knows this enemy");
            Record("door.role.noMateAvailable");
            return;
        }
        candidates.Sort((a, b) => HorizontalDistance(a.Position, geo.Center).CompareTo(HorizontalDistance(b.Position, geo.Center)));

        string overwatchName = "none";
        string rearName = "none";
        int index = 0;
        if (FindOverwatchPoint(geo, out Vector3 overwatch))
        {
            BotComponent mate = candidates[index++];
            mate.DoorTactic.ReceiveRole(
                new RoleAssignment
                {
                    Role = EPlan.Overwatch,
                    Leader = Bot,
                    EnemyProfileId = enemyId,
                    Door = geo.Data,
                    Center = geo.Center,
                    BotSide = geo.BotSide,
                    Point = overwatch,
                    Look = geo.Center + Vector3.up * 1.2f,
                    Until = Time.time + 3f,
                }
            );
            leader.SupportIds.Add(mate.ProfileId);
            overwatchName = mate.name;
            Record("door.role.overwatchAssigned");
        }
        else
        {
            Record("door.role.noOverwatchPoint");
        }
        if (index < candidates.Count)
        {
            BotComponent mate = candidates[index];
            Vector3 away = mate.Position - geo.Center;
            away.y = 0f;
            away = away.sqrMagnitude > 0.01f ? away.normalized : geo.BotSide;
            mate.DoorTactic.ReceiveRole(
                new RoleAssignment
                {
                    Role = EPlan.RearGuard,
                    Leader = Bot,
                    EnemyProfileId = enemyId,
                    Door = geo.Data,
                    Center = geo.Center,
                    BotSide = geo.BotSide,
                    Point = mate.Position,
                    Look = mate.Position + away * 10f + Vector3.up * 1.3f,
                    Until = Time.time + 3f,
                }
            );
            leader.SupportIds.Add(mate.ProfileId);
            rearName = mate.name;
            Record("door.role.rearGuardAssigned");
        }
        if (LogOn) Log($"{Who()} squad roles for door {geo.Data.Id}: overwatch={overwatchName} rearGuard={rearName} (candidates={candidates.Count})");
    }

    private List<BotComponent> FindRoleCandidates(DoorGeometry geo, string enemyId)
    {
        var result = new List<BotComponent>();
        var members = Bot.Squad.Members;
        if (members == null)
        {
            return result;
        }
        foreach (var member in members.Values)
        {
            if (member == null || ReferenceEquals(member, Bot) || member.IsDead || member.DoorTactic == null || member.DoorTactic.Active)
            {
                continue;
            }
            Enemy theirs = member.GoalEnemy;
            if (theirs == null || theirs.EnemyProfileId != enemyId || theirs.IsVisible)
            {
                continue;
            }
            Vector3 toMate = member.Position - geo.Center;
            toMate.y = 0f;
            if (toMate.magnitude > Settings.SquadRoleMaxDistance || Vector3.Dot(toMate, geo.BotSide) < 0f)
            {
                continue;
            }
            result.Add(member);
        }
        return result;
    }

    private bool FindOverwatchPoint(DoorGeometry geo, out Vector3 result)
    {
        // Opposite edge of the frame from the leader's stack, back far enough for a cross angle and to
        // stay out of the door grenade's teammate radius.
        float side = -Mathf.Sign(Vector3.Dot(Bot.Position - geo.Center, geo.Axis));
        if (side == 0f)
        {
            side = -1f;
        }
        float[] depths = [7f, 6.5f, 6f, 5.5f];
        float[] laterals = [geo.HalfWidth + 1.5f, geo.HalfWidth + 0.8f, 0f];
        foreach (float depth in depths)
        {
            foreach (float lateral in laterals)
            {
                Vector3 raw = geo.Center + geo.BotSide * depth + geo.Axis * side * lateral;
                if (SampleOnBotSide(raw, geo, out Vector3 point) && Bot.Mover.CanGoToPoint(point, out _, true))
                {
                    result = point;
                    return true;
                }
            }
        }
        result = default;
        return false;
    }

    private void ReceiveRole(RoleAssignment role)
    {
        _pendingRole = role;
    }

    /// <summary>
    /// Support side: picked up from ShallUse on this bot's own decision tick.
    /// </summary>
    private bool TryStartSupportRole(Enemy enemy, out string reason)
    {
        RoleAssignment role = _pendingRole;
        reason = string.Empty;
        if (role == null)
        {
            return false;
        }
        _pendingRole = null;
        if (!TacticsOn || !Settings.SquadRoles)
        {
            reason = "rolesDisabled";
            return false;
        }
        if (role.Until < Time.time || role.Leader == null || role.Leader.IsDead || role.Leader.DoorTactic.LeadingDoorId != role.Door.Id)
        {
            reason = "roleExpired";
            Record("door.role.expiredBeforeStart");
            return false;
        }
        if (enemy == null || enemy.EnemyProfileId != role.EnemyProfileId || enemy.IsVisible)
        {
            reason = "roleEnemyMismatch";
            Record("door.role.enemyMismatch");
            return false;
        }
        var s = new Session
        {
            Plan = role.Role,
            Enemy = enemy,
            Door = role.Door,
            Center = role.Center,
            BotSide = role.BotSide,
            InsidePoint = role.Center - role.BotSide * 1.5f + Vector3.up * 1.2f,
            OverwatchPoint = role.Point,
            HoldLook = role.Look,
            HoldTime = SESSION_MAX_TIME,
            HoldPose = role.Role == EPlan.Overwatch ? 0.6f : 0.8f,
            IsSupport = true,
            Leader = role.Leader,
            StartTime = Time.time,
            FirstStep = role.Role switch
            {
                EPlan.Overwatch => EStep.MoveToOverwatch,
                _ => EStep.Hold,
            },
        };
        _session = s;
        if (ActionObserved != null) Record($"door.role.start.{role.Role}");
        if (LogOn) Log(
            $"{Who()} START plan={role.Role} for leader {role.Leader.name} door={role.Door.Id} "
                + $"point={HorizontalDistance(role.Point, role.Center):0.0}m from door"
        );
        SetStep(s.FirstStep, "squadRole");
        reason = $"support:{role.Role}";
        return true;
    }

    /// <summary>
    /// Support bots end shortly after the leader stops working the door (done, dead, or switched).
    /// </summary>
    private bool LeaderStillOnDoor(Session s, float time)
    {
        BotComponent leader = s.Leader;
        if (leader == null || leader.IsDead)
        {
            End("leaderGone");
            return false;
        }
        if (leader.DoorTactic.LeadingDoorId == s.Door.Id)
        {
            s.LeaderGoneTime = -1f;
            return true;
        }
        if (s.LeaderGoneTime < 0f)
        {
            s.LeaderGoneTime = time;
        }
        if (time - s.LeaderGoneTime > 2f)
        {
            End("leaderDone");
            return false;
        }
        return true;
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
            if (hearing != null && hearing.TimeSincePositionUpdated < 3f)
            {
                Vector3 heardAt = hearing.Position;
                if (Vector3.Dot(heardAt - doorCenter, botSide) < -0.3f && HorizontalDistance(heardAt, doorCenter) < MAX_ENEMY_DOOR_DIST + 4f)
                {
                    continue;
                }
                float dist = HorizontalDistance(heardAt, Bot.Position);
                if (dist < 25f)
                {
                    if (!other.IsVisible && (Bot.Memory.Location.IsIndoors && Mathf.Abs(heardAt.y - Bot.Position.y) >= 2.5f)
                        && hearing.SoundType != SAINSoundType.Shot && hearing.SoundType != SAINSoundType.SuppressedShot)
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
    private bool CloseThirdPartyGunfire(Session s, out string what)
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
            if (other == null || ReferenceEquals(other, s.Enemy))
            {
                continue;
            }
            var hearing = other.KnownPlaces.LastHeardPlace;
            if (hearing == null || hearing.TimeSincePositionUpdated > 2f)
            {
                continue;
            }
            if (hearing.SoundType != SAINSoundType.Shot && hearing.SoundType != SAINSoundType.SuppressedShot)
            {
                continue;
            }
            float dist = HorizontalDistance(hearing.Position, Bot.Position);
            if (dist < maxDist)
            {
                what = $"third party {other.EnemyName} shooting {dist:0}m away";
                return true;
            }
        }
        return false;
    }

    // ---------------------------------------------------------------- listening

    /// <summary>
    /// True if running footsteps (sprint) were just heard from ANY known enemy within 20m of the bot or 7m of the
    /// door (user: "running sounds cancel everything"), or the room enemy jumped / landed / used the door near it.
    /// Plain walking doesn't count - someone sneaking up isn't committing yet.
    /// </summary>
    private bool EnemyComingOut(Session s, out string what)
    {
        what = string.Empty;
        var enemies = Bot.EnemyController.KnownEnemies;
        for (int i = 0; i < enemies.Count; i++)
        {
            Enemy enemy = enemies[i];
            var hearing = enemy?.KnownPlaces.LastHeardPlace;
            if (hearing == null || hearing.TimeSincePositionUpdated > 1.2f)
            {
                continue;
            }
            float toDoor = HorizontalDistance(hearing.Position, s.Center);
            float toBot = HorizontalDistance(hearing.Position, Bot.Position);
            bool near;
            switch (hearing.SoundType)
            {
                case SAINSoundType.Sprint:
                    near = toBot < 20f || toDoor < 7f;
                    break;
                case SAINSoundType.Jump:
                case SAINSoundType.Land:
                case SAINSoundType.Door:
                case SAINSoundType.DoorBreach:
                    near = ReferenceEquals(enemy, s.Enemy) && toDoor < 7f;
                    break;
                default:
                    near = false;
                    break;
            }
            if (near)
            {
                what = $"{hearing.SoundType} from {enemy.EnemyName} {toBot:0.0}m away ({toDoor:0.0}m from the door)";
                return true;
            }
        }
        return false;
    }

    // ---------------------------------------------------------------- emergency retreat

    private float _emergencyWindowUntil;
    private float _retreatUntil;

    /// <summary>
    /// Checked by EnemyDecisionClass before anything else (right after the ammo check). Right after a
    /// fake grenade/heal the bot's gun isn't up; if the enemy takes the bait and comes at the bot faster
    /// than it can shoot, run back to cover (SAIN Retreat) and re-take the fight from there. If the gun
    /// is already up this returns false and SAIN's normal StandAndShoot takes the shot.
    /// </summary>
    public bool ShallEmergencyRetreat(Enemy enemy, out string reason)
    {
        float time = Time.time;
        if (_retreatUntil > time)
        {
            if (!WeaponReady() || time < _retreatUntil - (3f - EMERGENCY_MIN_RETREAT_TIME))
            {
                reason = "emergencyRetreatActive";
                return true;
            }
            _retreatUntil = 0f;
            if (LogOn) Log($"{Who()} emergency retreat over: gun ready={WeaponReady()}, back to normal SAIN decisions");
        }
        if (_emergencyWindowUntil < time || enemy == null || WeaponReady())
        {
            reason = string.Empty;
            return false;
        }
        Vector3? known = enemy.KnownPlaces.LastKnownPosition;
        bool close = known != null && HorizontalDistance(known.Value, Bot.Position) < Settings.EmergencyRetreatDistance;
        // Only when the enemy is actually out and visible: a heard rush may be a fake, the tactic's own
        // sound check already cancels the trick and re-holds the door for that.
        bool coming = enemy.IsVisible;
        if (!close || !coming)
        {
            reason = string.Empty;
            return false;
        }
        _emergencyWindowUntil = 0f;
        _retreatUntil = time + 3f;
        if (LogOn) Log(
            $"{Who()} EMERGENCY RETREAT: enemy {(enemy.IsVisible ? "visible" : "heard")} at "
                + $"{HorizontalDistance(known.Value, Bot.Position):0.0}m while gun not ready (hands={Player.HandsController?.GetType().Name})"
        );
        Record("emergencyRetreat.start");
        CancelFakeHeal("emergencyRetreat");
        ForceRestoreWeapon();
        End("emergencyRetreat");
        reason = "emergencyRetreatStart";
        return true;
    }

    private bool WeaponReady()
    {
        var weaponManager = BotOwner.WeaponManager;
        if (weaponManager == null)
        {
            return false;
        }
        if (Player.HandsController is IGrenadeController || Player.HandsController is IMedsController)
        {
            return false;
        }
        return !weaponManager.Selector.IsChanging;
    }

    // ---------------------------------------------------------------- lifecycle
}
