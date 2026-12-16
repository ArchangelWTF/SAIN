using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace SAIN.SAINComponent.Classes.Tactics;

// The raid owns these groups. Independent squads can select the same physical door.
internal sealed class DoorReservationGroups
{
    private readonly ConditionalWeakTable<object, DoorReservations> _groups = new();

    internal DoorReservations For(object squadOrSoloBot)
    {
        return _groups.GetValue(squadOrSoloBot, static _ => new DoorReservations());
    }
}

// One board per squad. Tokens distinguish owners even if a revived bot reuses a profile.
internal sealed class DoorReservations
{
    internal sealed class Lease(int door, string owner, float deadline)
    {
        internal readonly int Door = door;
        internal readonly string Owner = owner;
        internal readonly float Deadline = deadline;
        internal float Until = deadline;
    }

    private readonly Dictionary<int, Lease> _claims = new();

    internal Lease Current(int door, float now)
    {
        if (!_claims.TryGetValue(door, out var lease))
        {
            return null;
        }

        if (now < lease.Until)
        {
            return lease;
        }

        _claims.Remove(door);
        return null;
    }

    internal bool TryAcquire(int door, string owner, float now, float deadline, float duration, out Lease lease)
    {
        lease = null;
        if (
            !float.IsFinite(now)
            || !float.IsFinite(deadline)
            || deadline <= now
            || !float.IsFinite(duration)
            || duration <= 0
            || string.IsNullOrEmpty(owner)
            || Current(door, now) != null
        )
        {
            return false;
        }

        lease = new Lease(door, owner, deadline) { Until = Math.Min(now + duration, deadline) };
        _claims.Add(door, lease);
        return true;
    }

    internal bool Renew(Lease lease, float now, float duration)
    {
        if (
            lease == null
            || !float.IsFinite(now)
            || !float.IsFinite(duration)
            || duration <= 0
            || !ReferenceEquals(Current(lease.Door, now), lease)
        )
        {
            return false;
        }

        lease.Until = Math.Min(now + duration, lease.Deadline);
        return true;
    }

    internal bool Release(Lease lease)
    {
        return lease != null
            && _claims.TryGetValue(lease.Door, out var current)
            && ReferenceEquals(current, lease)
            && _claims.Remove(lease.Door);
    }
}
