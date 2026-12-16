using System;
using System.Collections.Generic;
using System.Diagnostics;
using EFT.Interactive;
using SAIN.SAINComponent.Classes.Mover;
using SAIN.SAINComponent.Classes.Tactics.Contact;
using SAIN.SAINComponent.SubComponents.CoverFinder;
using UnityEngine;
using UnityEngine.AI;

namespace SAIN.SAINComponent.Classes.Tactics;

internal sealed partial class ContactManeuvers
{
    private static readonly DoorTransitBudget RelocationBudget = new();
    private static readonly float[] SearchRadii = { 5f, 8f, 12f, 17f, 23f };
    private List<(Vector3 point, float distance)> relocationPoints;
    private int relocationProbe;
    private CoverPoint relocationCover;

    private void StartRelocationSearch()
    {
        relocationProbe = 0;
        relocationCover = null;
        (relocationPoints ??= new(32)).Clear();
    }

    private void TickRelocationSearch()
    {
        if (!RelocationBudget.TryBegin(Time.timeAsDouble, bot.GetInstanceID()))
        {
            return;
        }
        long start = Stopwatch.GetTimestamp();
        try
        {
            const int bearings = 12;
            int radialCount = SearchRadii.Length * bearings;
            int index = relocationProbe++;
            var origin = V(relocation.Origin);
            var known = V(relocation.Known);
            if (index < radialCount)
            {
                float radius = SearchRadii[index / bearings];
                if (radius < Relocate.MinDistance || radius > Relocate.MaxDistance)
                {
                    return;
                }
                relocation.Trace.Samples++;
                float angle = (index % bearings * 30 + radius * 7) * Mathf.Deg2Rad;
                var guess = origin + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius;
                if (
                    !NavMesh.SamplePosition(guess, out var hit, 1.2f, NavMesh.AllAreas)
                    || Mathf.Abs(hit.position.y - origin.y) > 1.2f
                    || Flat(hit.position - guess).sqrMagnitude > 1
                )
                {
                    return;
                }
                var from = Flat(origin - known);
                var to = Flat(hit.position - known);
                if (
                    to.magnitude < Mathf.Max(4f, from.magnitude * .7f)
                    || Vector3.Angle(from, to) < Relocate.PreferredAngle
                    || !Physics.Linecast(known + Vector3.up * 1.5f, hit.position + Vector3.up * 1.3f, Mask, QueryTriggerInteraction.Ignore)
                )
                {
                    return;
                }
                relocationPoints.Add((hit.position, Flat(hit.position - origin).sqrMagnitude));
                relocation.Trace.ConcealedPoints++;
                return;
            }
            int rank = index - radialCount;
            if (rank == 0)
            {
                relocationPoints.Sort((a, b) => a.distance.CompareTo(b.distance));
            }
            if (rank >= Math.Min(8, relocationPoints.Count))
            {
                EndCover("relocate-no-usable-source-candidate");
                return;
            }
            var goal = relocationPoints[rank].point;
            var path = new PathData();
            var candidate = new RelocationCandidate
            {
                Id = "radial-" + rank,
                Position = P(goal),
                Distance = Flat(goal - origin).magnitude,
                Angle = Vector3.Angle(Flat(origin - known), Flat(goal - known)),
            };
            if (!TryRelocationSurface(goal, known, out var wall))
            {
                candidate.Refusal = "relocate-no-cover-surface";
            }
            else
            {
                path.CalcPath(bot.Transform.NavData.Position, goal);
                candidate.PathLength = path.PathLength;
                candidate.Safe = path.Path.status == NavMeshPathStatus.PathComplete && path.Path.corners.Length >= 2;
                if (!candidate.Safe)
                {
                    candidate.Refusal = "relocate-no-complete-bounded-route";
                }
            }
            relocation.DescribeAlternatives = bot.DiagnosticJournal != null;
            relocation.Candidate(candidate, Relocate);
            if (relocation.Select(candidate, Relocate))
            {
                relocationCover = new CoverPoint(bot, wall, path, goal);
            }
        }
        finally
        {
            RelocationBudget.Charge(Stopwatch.GetTimestamp() - start);
        }
    }

    private static bool TryRelocationSurface(Vector3 goal, Vector3 known, out Collider wall)
    {
        wall = null;
        if (
            !DoorPanelClearance.IsClear(goal)
            || !Physics.Linecast(known + Vector3.up * 1.5f, goal + Vector3.up * 1.3f, out var hit, Mask, QueryTriggerInteraction.Ignore)
            || hit.collider == null
        )
        {
            return false;
        }
        wall = hit.collider;
        if (wall.GetComponentInParent<Door>() != null)
        {
            return false;
        }
        var season = SeasonsController.Controller?.Season;
        if (
            season is ESeason.Autumn or ESeason.AutumnLate or ESeason.Winter
            && Physics.CheckSphere(goal + Vector3.up, .05f, LayersMaskController.Foliage, QueryTriggerInteraction.Collide)
        )
        {
            Vector3 towardThreat = known - goal;
            return Physics.Raycast(
                goal + Vector3.up,
                towardThreat.normalized,
                Mathf.Min(3, towardThreat.magnitude),
                Mask,
                QueryTriggerInteraction.Ignore
            );
        }
        return true;
    }
}
