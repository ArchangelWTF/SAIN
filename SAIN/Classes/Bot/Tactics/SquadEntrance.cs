using System;
using System.Collections.Generic;
using System.Numerics;
using SAIN.SAINComponent.Classes.Mover;

namespace SAIN.SAINComponent.Classes.Tactics;

internal static class SquadEntrance
{
    internal static bool TryWatchPoint(Doorway frame, IReadOnlyList<Vector3> primary, Vector3 contact, out Vector3 watch)
    {
        watch = default;
        if (
            !float.IsPositiveInfinity(frame.RouteDistance(primary, 35f))
            || Vector3.DistanceSquared(frame.Center, contact) > 144f
            || Math.Abs(frame.Center.Y - contact.Y) > 1.5f
        )
        {
            return false;
        }

        float side = frame.Side(contact);
        if (!float.IsFinite(side) || Math.Abs(side) < .05f)
        {
            return false;
        }

        var normal = Vector3.Cross(Vector3.UnitY, frame.Axis);
        watch = frame.Center - normal * (Math.Sign(side) * 2.5f);
        return true;
    }
}
