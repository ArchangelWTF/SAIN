using System.Collections.Generic;
using System.Diagnostics;
using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.Classes.Mover;
using UnityEngine;
using UnityEngine.AI;

namespace SAIN.SAINComponent.Classes.Tactics;

public partial class DoorTacticClass
{
    private sealed class RecoveryMove
    {
        internal Enemy Enemy;
        internal Vector3 Origin;
        internal Vector3 Contact;
        internal Vector3 Destination;
        internal NavMeshPath Route;
        internal IBotPathData Owned;
        internal int Candidates;
        internal bool Planned;
        internal bool HoldObserved;
        internal bool Arrived;
        internal float CheckAt;
    }

    private static readonly DoorTransitBudget _recoveryBudget = new();
    private RecoveryMove _recovery;

    internal ECombatDecision RecoveryDecision
    {
        get { return _recovery?.Route == null ? ECombatDecision.Freeze : ECombatDecision.Retreat; }
    }

    private void ReleaseRecovery()
    {
        if (_recovery?.Owned != null)
        {
            Bot.Mover?.CancelTacticalRoute(_recovery.Route);
        }

        _recovery = null;
        _retreat = default;
    }

    private bool PlanRecovery()
    {
        var move = _recovery;
        if (move.Planned)
        {
            return true;
        }

        if ((Bot.Position - move.Origin).sqrMagnitude > .25f)
        {
            ReleaseRecovery();
            return false;
        }

        if (!_recoveryBudget.TryBegin(Time.timeAsDouble, Bot.GetInstanceID()))
        {
            return true;
        }

        long start = Stopwatch.GetTimestamp();
        try
        {
            if (move.Candidates == 0 && HasSceneCover(move.Origin, move.Contact))
            {
                move.Planned = true;
                return true;
            }

            var axis = move.Origin - move.Contact;
            axis.y = 0f;
            axis.Normalize();
            var side = new Vector3(axis.z, 0f, -axis.x);
            var offset = move.Candidates++ switch
            {
                0 => axis * 2f,
                1 => axis * 3f,
                2 => axis + side * 2f,
                _ => axis - side * 2f,
            };
            if (NavMesh.SamplePosition(move.Origin + offset, out var end, .6f, NavMesh.AllAreas))
            {
                var route = new NavMeshPath();
                if (
                    NavMesh.CalculatePath(Bot.Position, end.position, NavMesh.AllAreas, route)
                    && route.status == NavMeshPathStatus.PathComplete
                    && ValidRecoveryPath(route.corners, 0, end.position)
                )
                {
                    move.Route = route;
                    move.Destination = end.position;
                }
            }

            move.Planned = move.Route != null || move.Candidates >= 4;
            return true;
        }
        finally
        {
            _recoveryBudget.Charge(Stopwatch.GetTimestamp() - start);
        }
    }

    private static bool HasSceneCover(Vector3 origin, Vector3 contact)
    {
        Vector3 eye = contact + Vector3.up * 1.4f;
        int hits = 0;
        for (int i = 0; i < 3; i++)
        {
            if (
                Physics.Linecast(
                    origin + Vector3.up * (.6f + i * .5f),
                    eye,
                    LayersMaskController.HighPolyWithTerrainMask,
                    QueryTriggerInteraction.Ignore
                )
                && ++hits >= 2
            )
            {
                return true;
            }
        }

        return false;
    }

    private bool ValidRecoveryPath(IReadOnlyList<Vector3> corners, int next, Vector3 destination)
    {
        if (
            corners == null
            || corners.Count is < 2 or > 8
            || next < 0
            || next >= corners.Count
            || (corners[corners.Count - 1] - destination).sqrMagnitude > .25f
        )
        {
            return false;
        }

        Vector3 from = Bot.Position;
        if (_recovery.Owned == null && (corners[0] - from).sqrMagnitude > .25f)
        {
            return false;
        }

        float total = 0f;
        for (int i = next; i < corners.Count; i++)
        {
            Vector3 end = corners[i];
            float length = Vector3.Distance(from, end);
            if (length < .001f)
            {
                continue;
            }

            total += length;
            if (
                !DoorRecoveryWindow.WithinPathLimit(total, Settings.EmergencyMaxPath)
                || NavMesh.Raycast(from, end, out _, NavMesh.AllAreas)
                || !DoorEntryClearance.IsMovementClear(Player, from, end)
            )
            {
                return false;
            }

            from = end;
        }

        return DoorRecoveryWindow.WithinPathLimit(total, Settings.EmergencyMaxPath);
    }

    internal bool TickRecovery(ECombatDecision action)
    {
        var move = _recovery;
        if (move == null)
        {
            return false;
        }

        // BigBrain can finish dispatching the previous action after the new one has been requested.
        if (action != RecoveryDecision)
        {
            return false;
        }

        float now = Time.time;
        if (
            !_retreat.Waiting(now, HasReadyWeapon)
            || !ReferenceEquals(Bot.GoalEnemy, move.Enemy)
            || Bot.Decision.CurrentCombatDecision != action
            || !Bot.SAINLayersActive
        )
        {
            ReleaseRecovery();
            return false;
        }

        if (move.Route == null)
        {
            if (move.Planned && !move.HoldObserved)
            {
                move.HoldObserved = true;
                Record("emergencyRetreat.hold", doorId: _emergencyDoorId);
            }

            return true;
        }

        if (move.Arrived)
        {
            return true;
        }

        if (move.Owned == null)
        {
            if (Bot.Mover.WalkToPointByWay(move.Route, true, .4f, false))
            {
                move.Owned = Bot.Mover.FindTacticalRoute(move.Route);
            }

            if (move.Owned == null)
            {
                ReleaseRecovery();
                return false;
            }

            Record("emergencyRetreat.move", doorId: _emergencyDoorId);
            move.CheckAt = now + .25f;
        }

        if ((Bot.Position - move.Destination).sqrMagnitude <= .36f)
        {
            move.Arrived = true;
            Bot.Mover.CancelTacticalRoute(move.Route);
            Record("emergencyRetreat.arrived", doorId: _emergencyDoorId);
            return true;
        }

        if (!ReferenceEquals(Bot.Mover.FindTacticalRoute(move.Route), move.Owned))
        {
            ReleaseRecovery();
            return false;
        }

        if (now < move.CheckAt)
        {
            return true;
        }

        if (!_recoveryBudget.TryBegin(Time.timeAsDouble, Bot.GetInstanceID()))
        {
            if (now - move.CheckAt <= .5f)
            {
                return true;
            }

            ReleaseRecovery();
            return false;
        }

        long start = Stopwatch.GetTimestamp();
        try
        {
            if (
                move.Owned.PathStatus == NavMeshPathStatus.PathComplete
                && ValidRecoveryPath(move.Owned.PathPoints, move.Owned.CurrentIndex, move.Destination)
            )
            {
                move.CheckAt = now + .25f;
                return true;
            }
        }
        finally
        {
            _recoveryBudget.Charge(Stopwatch.GetTimestamp() - start);
        }

        ReleaseRecovery();
        return false;
    }
}
