using System.Collections.Generic;
using EFT;
using SAIN.Components;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.Classes.Mover;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.Tactics;

public partial class DoorTacticClass
{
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
        public object LeaderOwner;
        public DoorSupportOperation.Lease Lease;
        public HashSet<string> ExemptRecipients;
        public IBotPathData Path;
        public float PathStarted;
    }

    private RoleAssignment _pendingRole;
    private RoleAssignment _activeSupport;
    private DoorSupportOperation.Slot _supportSlot;

    internal void OfferEntrySupport(DoorDataStruct data, object entry)
    {
        var enemy = Bot.GoalEnemy;
        if (
            !Settings.SquadRoles
            || !TacticsOn
            || entry == null
            || enemy == null
            || Bot.Squad?.Members?.Count <= 1
            || data.Link == null
            || !DoorOpener.TryDoorway(data.Link, out var frame)
        )
        {
            return;
        }

        Vector3 center = new(frame.Center.X, frame.Center.Y, frame.Center.Z);
        Vector3 axis = new(frame.Axis.X, 0, frame.Axis.Z);
        Vector3 normal = Vector3.Cross(Vector3.up, axis);
        var geo = new DoorGeometry
        {
            Data = data,
            Center = center,
            Axis = axis,
            HalfWidth = frame.HalfWidth,
            BotSide = Vector3.Dot(Bot.Position - center, normal) >= 0 ? normal : -normal,
        };
        AssignSquadRoles(entry, enemy, geo, null);
    }

    private bool StillLeading(object owner)
    {
        return ReferenceEquals(_session, owner) || ReferenceEquals(Bot.DoorOpener.TacticalEntryOwner, owner);
    }

    /// <summary>
    /// Leader side: the nearest teammate who knows the same enemy gets Overwatch (cross angle on the
    /// door from the other edge, 5.5-7m back so a door grenade doesn't get cancelled), the next one
    /// gets Rear Guard (holds where it is and watches away from the door). Assignments expire in 3s if
    /// the teammate's own decision loop doesn't pick them up.
    /// </summary>
    private void AssignSquadRoles(Session leader, DoorGeometry geo)
    {
        AssignSquadRoles(leader, leader.Enemy, geo, leader.SupportIds);
    }

    private void AssignSquadRoles(object leader, Enemy enemy, DoorGeometry geo, HashSet<string> exemptRecipients)
    {
        var members = Bot.Squad.Members;
        if (members == null || members.Count <= 1)
        {
            Record("door.role.solo");
            return;
        }

        string enemyId = enemy.EnemyProfileId;
        List<BotComponent> candidates = FindRoleCandidates(geo, enemyId);
        if (candidates.Count == 0)
        {
            if (LogOn)
            {
                Log($"{Who()} squad roles: no teammate near the door who knows this enemy");
            }

            Record("door.role.noMateAvailable");
            return;
        }

        candidates.Sort((a, b) => HorizontalDistance(a.Position, geo.Center).CompareTo(HorizontalDistance(b.Position, geo.Center)));

        string overwatchName = "none";
        string rearName = "none";
        var operation = new DoorSupportOperation(Time.time + Settings.SquadRoleDuration, Settings.SquadRoleLimit);
        int index = 0;
        if (FindOverwatchPoint(geo, out Vector3 overwatch))
        {
            BotComponent mate = candidates[index++];
            bool offered = mate.DoorTactic.ReceiveRole(
                operation,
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
                    LeaderOwner = leader,
                    ExemptRecipients = exemptRecipients,
                }
            );
            if (offered)
            {
                overwatchName = mate.name;
                Record("door.role.overwatchAssigned", doorId: geo.Data.Id);
            }
        }
        else
        {
            Record("door.role.noOverwatchPoint");
        }

        if (Settings.SquadRoleLimit > 1 && index < candidates.Count)
        {
            BotComponent mate = candidates[index];
            Vector3 away = mate.Position - geo.Center;
            away.y = 0f;
            away = away.sqrMagnitude > 0.01f ? away.normalized : geo.BotSide;
            bool offered = mate.DoorTactic.ReceiveRole(
                operation,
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
                    LeaderOwner = leader,
                    ExemptRecipients = exemptRecipients,
                }
            );
            if (offered)
            {
                rearName = mate.name;
                Record("door.role.rearGuardAssigned", doorId: geo.Data.Id);
            }
        }

        if (LogOn)
        {
            Log(
                $"{Who()} squad roles for door {geo.Data.Id}: overwatch={overwatchName} rearGuard={rearName} (candidates={candidates.Count})"
            );
        }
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
            if (
                member == null
                || ReferenceEquals(member, Bot)
                || member.IsDead
                || !member.BotActive
                || member.GameEnding
                || member.DoorTactic == null
                || !member.DoorTactic.TacticsOn
                || member.DoorTactic.Active
                || member.DoorOpener.HasTacticalEntry
            )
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

    private bool ReceiveRole(DoorSupportOperation operation, RoleAssignment role)
    {
        if (
            _pendingRole != null
            && (
                !_pendingRole.Lease.IsLive(Time.time)
                || !_pendingRole.Leader
                || !_pendingRole.Leader.DoorTactic.StillLeading(_pendingRole.LeaderOwner)
            )
        )
        {
            ReleaseSupport(ref _pendingRole);
        }

        var lease = operation.Offer(_supportSlot ??= new(), role.Role == EPlan.RearGuard, Time.time, Settings.SquadRoleOfferLifetime);
        if (lease == null)
        {
            return false;
        }

        var positions = GameWorldComponent.Instance?.DoorSupportPositions;
        if (positions == null || !positions.Reserve(lease, new(role.Point.x, role.Point.y, role.Point.z), Time.time))
        {
            lease.Release();
            return false;
        }

        role.Lease = lease;
        role.ExemptRecipients?.Add(Bot.ProfileId);
        _pendingRole = role;
        return true;
    }

    private void ReleaseSupport(ref RoleAssignment role)
    {
        if (role == null)
        {
            return;
        }

        if (role.Path != null)
        {
            if (
                ReferenceEquals(role.Path, Bot.Mover.ActivePath)
                && role.Path.TimeStarted == role.PathStarted
                && (role.Path.Destination - role.Point).sqrMagnitude <= .25f
            )
            {
                role.Path.Cancel();
            }

            role.Path = null;
        }

        role.ExemptRecipients?.Remove(Bot.ProfileId);
        role.Lease.Release();
        role = null;
    }

    private bool HasSupportExemption(HashSet<string> recipients)
    {
        if (_pendingRole != null && !_pendingRole.Lease.IsLive(Time.time))
        {
            ReleaseSupport(ref _pendingRole);
        }

        var role = _activeSupport ?? _pendingRole;
        return role != null && ReferenceEquals(recipients, role.ExemptRecipients) && role.Lease.IsLive(Time.time);
    }

    private void ObserveSupportPath()
    {
        var role = _activeSupport;
        var path = Bot.Mover.ActivePath;
        if (role == null || path == null || path.TimeStarted < 0 || (path.Destination - role.Point).sqrMagnitude > .25f)
        {
            return;
        }

        role.Path = path;
        role.PathStarted = path.TimeStarted; // SAIN recycles the same two path objects for later orders.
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

        if (!TacticsOn || !Settings.SquadRoles)
        {
            ReleaseSupport(ref _pendingRole);
            reason = "rolesDisabled";
            return false;
        }

        if (
            !role.Lease.IsLive(Time.time)
            || role.Leader == null
            || role.Leader.IsDead
            || !role.Leader.DoorTactic.StillLeading(role.LeaderOwner)
        )
        {
            ReleaseSupport(ref _pendingRole);
            reason = "roleExpired";
            Record("door.role.expiredBeforeStart");
            return false;
        }

        if (enemy == null || enemy.EnemyProfileId != role.EnemyProfileId || enemy.IsVisible)
        {
            ReleaseSupport(ref _pendingRole);
            reason = "roleEnemyMismatch";
            Record("door.role.enemyMismatch");
            return false;
        }

        if (!role.Lease.Accept(Time.time))
        {
            ReleaseSupport(ref _pendingRole);
            reason = "roleExpired";
            return false;
        }

        _pendingRole = null;
        _activeSupport = role;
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
        if (ActionObserved != null)
        {
            Record($"door.role.start.{role.Role}");
        }

        if (LogOn)
        {
            Log(
                $"{Who()} START plan={role.Role} for leader {role.Leader.name} door={role.Door.Id} "
                    + $"point={HorizontalDistance(role.Point, role.Center):0.0}m from door"
            );
        }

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
        if (leader == null || leader.IsDead || _activeSupport == null)
        {
            End("leaderGone");
            return false;
        }

        if (!Settings.SquadRoles || !_activeSupport.Lease.IsLive(time))
        {
            End("supportBudgetEnded");
            return false;
        }

        if (leader.DoorTactic.StillLeading(_activeSupport.LeaderOwner))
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
}
