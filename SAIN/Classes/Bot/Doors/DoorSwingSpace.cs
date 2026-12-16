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

        var panels = LivePanels(door);
        if (panels.Count > 16)
        {
            return false;
        }

        foreach (var panel in panels)
        {
            bounds = panel.bounds;
            // Some door models lie on their side, so only world space tells which way is up
            var flat = bounds.center - door.transform.position;
            flat.y = 0;
            local = Quaternion.Inverse(door.transform.rotation) * flat;
            half = flat.magnitude;
            if (half >= .15f && half <= 2)
            {
                return true;
            }
        }

        return false;
    }

    internal static bool TryGetSwing(Door door, out DoorSwing swing)
    {
        swing = default;
        return TryGetLeaf(door, out var hinge, out var shut, out var open)
            && DoorSwing.TryCreate(new(hinge.x, hinge.y, hinge.z), new(shut.x, 0f, shut.z), new(open.x, 0f, open.z), out swing);
    }

    // The hinge is at floor height. Both leaves run from the hinge to the free end.
    internal static bool TryGetLeaf(Door door, out Vector3 hinge, out Vector3 shut, out Vector3 open)
    {
        hinge = default;
        shut = default;
        open = default;
        if (door == null || door is SlidingDoor || !LeafFrame(door, out var local, out _, out var bounds))
        {
            return false;
        }

        var parent = door.transform.parent.rotation;
        shut = door.GetDoorRotation(door.GetAngle(EDoorState.Shut)) * parent * (local * 2f);
        open = door.GetDoorRotation(door.GetAngle(EDoorState.Open)) * parent * (local * 2f);
        shut.y = 0f;
        open.y = 0f;
        hinge = door.transform.position;
        hinge.y = bounds.min.y;
        return true;
    }

    internal static bool StandsInSwing(Door door, Vector3 position)
    {
        return door.DoorState == EDoorState.Shut
            && TryGetSwing(door, out var swing)
            && swing.Contains(new(position.x, position.y, position.z));
    }

    // Sweep the whole rotating leaf, not only its destination. Queries ignore its own collider and include actors.
    internal static bool SwingClear(Door door, float from, float to, BotComponent owner)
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
