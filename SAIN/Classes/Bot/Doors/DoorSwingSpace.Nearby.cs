using System;
using EFT.Interactive;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.Mover;

internal static partial class DoorSwingSpace
{
    private static readonly Collider[] _leafHits = new Collider[32];
    private static int? _leafMask;

    // Voxel links span rooms and floors. Query the physical leaves touching the bot or its route.
    internal static Door NearestPhysicalLeaf(Vector3 start, Vector3 end, float radius, Func<Door, bool> eligible, out float distance)
    {
        int mask = _leafMask ??= (1 << LayersMaskController.DoorLayer) | LayerMask.GetMask("DoorLowPolyCollider", "LowPolyCollider");
        int count =
            (end - start).sqrMagnitude == 0
                ? Physics.OverlapSphereNonAlloc(start, radius, _leafHits, mask, QueryTriggerInteraction.Ignore)
                : Physics.OverlapCapsuleNonAlloc(start, end, radius, _leafHits, mask, QueryTriggerInteraction.Ignore);
        distance = float.PositiveInfinity;
        Door nearest = null;
        try
        {
            if (count >= _leafHits.Length)
            {
                return null;
            }
            for (int i = 0; i < count; i++)
            {
                var hit = _leafHits[i];
                if (hit == null)
                {
                    continue;
                }
                var door = hit.GetComponentInParent<Door>();
                if (door == null || (eligible != null && !eligible(door)))
                {
                    continue;
                }
                float separation = Vector3.Distance(hit.bounds.ClosestPoint(start), start);
                if (separation < distance)
                {
                    distance = separation;
                    nearest = door;
                }
            }
            return nearest;
        }
        finally
        {
            Array.Clear(_leafHits, 0, count);
        }
    }
}
