using System;
using System.Collections.Generic;
using System.Numerics;

namespace SAIN.SAINComponent.Classes.Tactics;

// Each recipient has one slot. Each leader session owns one operation, independently of the door ID.
internal sealed class DoorSupportOperation(float deadline, int maximum)
{
    internal sealed class Positions
    {
        private readonly List<Lease> _reserved = new();

        internal bool Reserve(Lease lease, Vector3 point, float now)
        {
            for (int i = _reserved.Count - 1; i >= 0; i--)
            {
                var other = _reserved[i];
                if (!other.IsLive(now))
                {
                    _reserved.RemoveAt(i);
                }
                else if (Vector3.DistanceSquared(other.Point, point) < 2.25f)
                {
                    return false;
                }
            }

            lease.Point = point;
            _reserved.Add(lease);
            return true;
        }
    }

    internal sealed class Slot
    {
        internal Lease Current { get; set; }
    }

    internal sealed class Lease(DoorSupportOperation operation, Slot recipient, bool rear, float offerUntil)
    {
        internal readonly DoorSupportOperation Operation = operation;
        internal readonly Slot Recipient = recipient;
        internal readonly bool Rear = rear;
        internal readonly float OfferUntil = offerUntil;

        internal bool Accepted { get; private set; }

        internal Vector3 Point;

        internal bool IsLive(float now)
        {
            return ReferenceEquals(Recipient.Current, this) && now < Operation.Deadline && (Accepted || now < OfferUntil);
        }

        internal bool Accept(float now)
        {
            if (!IsLive(now))
            {
                return false;
            }

            Accepted = true;
            return true;
        }

        internal void Release()
        {
            if (ReferenceEquals(Recipient.Current, this))
            {
                Recipient.Current = null;
            }
        }
    }

    internal readonly float Deadline = deadline;
    private Lease _first;
    private Lease _second;

    internal Lease Offer(Slot recipient, bool rear, float now, float offerSeconds)
    {
        if (
            recipient == null
            || maximum < 1
            || (rear && maximum < 2)
            || !(offerSeconds > 0)
            || !(now < Deadline)
            || float.IsInfinity(Deadline)
        )
        {
            return null;
        }

        var incumbent = rear ? _second : _first;
        if (incumbent?.IsLive(now) == true || recipient.Current?.IsLive(now) == true)
        {
            return null;
        }

        var lease = new Lease(this, recipient, rear, Math.Min(now + offerSeconds, Deadline));
        recipient.Current = lease;
        if (rear)
        {
            _second = lease;
        }
        else
        {
            _first = lease;
        }

        return lease;
    }
}
