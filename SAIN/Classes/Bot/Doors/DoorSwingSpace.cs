using System;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using SAIN.Components;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.Mover;

internal static partial class DoorSwingSpace
{
    private static readonly Collider[] _swingHits = new Collider[32];

    internal static bool LeafFrame(Door door, out Vector3 local, out float half)
    {
        return LeafFrame(door, out local, out half, out _);
    }

    private static bool LeafFrame(Door door, out Vector3 local, out float half, out Bounds bounds)
    {
        local = default;
        half = 0;
        bounds = default;
        if (door.transform.parent == null)
        {
            return false;
        }
        var panels = door.CollisionColliders;
        if (panels == null || panels.Count > 16)
        {
            return false;
        }
        foreach (var panel in panels)
        {
            if (panel == null || !panel.enabled || panel.isTrigger || !panel.gameObject.activeInHierarchy)
            {
                continue;
            }
            bounds = panel.bounds;
            local = Quaternion.Inverse(door.transform.rotation) * (bounds.center - door.transform.position);
            var flat = local;
            flat.y = 0;
            half = flat.magnitude;
            if (half >= .15f && half <= 2)
            {
                return true;
            }
        }
        return false;
    }

    // Sweep the whole rotating leaf, not only its destination. Queries ignore its own collider and include actors.
    internal static bool SwingClear(Door door, float from, float to, BotComponent owner, bool protectHuman)
    {
        float delta = Math.Abs(to - from);
        if (
            !float.IsFinite(delta)
            || delta > 360
            || !LeafFrame(door, out var local, out var half, out var bounds)
            || !DoorMotion.TrySweepHeights(bounds.min.y, bounds.max.y, out float lower, out float upper)
        )
        {
            return false;
        }
        var players = Singleton<GameWorld>.Instance?.AllAlivePlayersList;
        if (players == null || players.Count > 256)
        {
            return false;
        }
        var hinge = door.transform.position;
        var humanRange = protectHuman ? SAINPlugin.LoadedPreset.GlobalSettings.General.Doors.DoorHumanClearance : 0f;
        float reach = half * 1.8f + .4f;
        Span<Vector3> nearby = stackalloc Vector3[32];
        int nearbyCount = 0;
        int ownerIndex = -1;
        foreach (var player in players)
        {
            if (player == null)
            {
                continue;
            }
            var position = player.Position;
            var offset = position - hinge;
            if (protectHuman && !player.IsAI && offset.sqrMagnitude < humanRange * humanRange)
            {
                return false;
            }
            if (position.y > bounds.max.y || position.y + 2f < bounds.min.y || offset.x * offset.x + offset.z * offset.z > reach * reach)
            {
                continue;
            }
            if (nearbyCount == nearby.Length)
            {
                return false;
            }
            if (player == owner.Player)
            {
                ownerIndex = nearbyCount;
            }
            nearby[nearbyCount++] = position;
        }
        local.y = 0;
        int steps = Math.Max(1, (int)Math.Ceiling(delta / 10));
        var q0 = door.transform.rotation;
        var baseRotation = door.transform.parent.rotation;
        try
        {
            for (int i = 1; i <= steps; i++)
            {
                var q = door.GetDoorRotation((float)DoorMotion.At(from, to, i, steps)) * baseRotation;
                for (int j = 1; j <= 3; j++)
                {
                    var segment = local * (j * .6f);
                    var point = hinge + q * segment;
                    point.y = lower;
                    var top = point;
                    top.y = upper;
                    int count = Physics.OverlapCapsuleNonAlloc(
                        point,
                        top,
                        DoorMotion.SweepRadius,
                        _swingHits,
                        LayersMaskController.PlayerStaticDoorMask,
                        QueryTriggerInteraction.Ignore
                    );
                    if (count >= _swingHits.Length)
                    {
                        return false;
                    }
                    for (int k = 0; k < count; k++)
                    {
                        if (_swingHits[k] != null && _swingHits[k].GetComponentInParent<Door>() != door)
                        {
                            return false;
                        }
                    }
                    for (int k = 0; k < nearbyCount; k++)
                    {
                        var diff = nearby[k] - point;
                        diff.y = 0;
                        if (diff.sqrMagnitude < .16f)
                        {
                            var before = hinge + q0 * segment;
                            before.y = point.y;
                            var prior = nearby[k] - before;
                            prior.y = 0;
                            if (k == ownerIndex && diff.sqrMagnitude >= prior.sqrMagnitude + .0001f)
                            {
                                continue;
                            }
                            return false;
                        }
                    }
                }
            }
            return true;
        }
        finally
        {
            Array.Clear(_swingHits, 0, _swingHits.Length);
        }
    }
}
