using System;
using System.Collections.Generic;
using EFT.Interactive;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.Mover;

internal static partial class DoorSwingSpace
{
    private static readonly Collider[] _leafHits = new Collider[32];
    private static readonly List<Collider> _panels = new();
    private static readonly List<Collider> _children = new();
    private static int? _leafMask;

    private static int LeafMask
    {
        get { return _leafMask ??= (1 << LayersMaskController.DoorLayer) | LayerMask.GetMask("DoorLowPolyCollider", "LowPolyCollider"); }
    }

    // Voxel links span rooms and floors. Query the physical leaves touching the bot or its route.
    internal static Door NearestPhysicalLeaf(Vector3 start, Vector3 end, float radius, Func<Door, bool> eligible, out float distance)
    {
        int mask = LeafMask;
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

    // The game caches the panels of the model a door started with. Another model can be the active one.
    // The list is reused by the next call.
    internal static List<Collider> LivePanels(Door door)
    {
        _panels.Clear();
        var cached = door.CollisionColliders;
        if (cached != null)
        {
            foreach (var panel in cached)
            {
                if (IsLive(panel))
                {
                    _panels.Add(panel);
                }
            }
        }

        if (_panels.Count != 0)
        {
            return _panels;
        }

        int mask = LeafMask;
        door.GetComponentsInChildren(false, _children);
        foreach (var child in _children)
        {
            if ((mask & (1 << child.gameObject.layer)) != 0 && IsLive(child))
            {
                _panels.Add(child);
            }
        }

        _children.Clear();
        return _panels;
    }

    private static bool IsLive(Collider panel)
    {
        return panel != null && panel.enabled && !panel.isTrigger && panel.gameObject.activeInHierarchy;
    }
}
