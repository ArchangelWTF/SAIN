using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;

namespace SAIN.SAINComponent.Classes.Mover;

// zzap's path-aware door traversal, using COMET's bounded route, floor and progress checks.
internal readonly struct Doorway
{
    private readonly Vector3 _center;
    private readonly Vector3 _axis;
    private readonly Vector3 _normal;
    private readonly float _halfWidth;

    private Doorway(Vector3 center, Vector3 axis, float halfWidth)
    {
        _center = center;
        _axis = axis;
        _normal = new Vector3(axis.Z, 0f, -axis.X);
        _halfWidth = halfWidth;
    }

    internal static bool TryCreate(Vector3 a, Vector3 b, float bottom, out Doorway doorway)
    {
        doorway = default;
        var axis = new Vector3(b.X - a.X, 0f, b.Z - a.Z);
        float width = axis.Length();
        if (!(width >= .4f && width <= 4f && Math.Abs(a.Y - b.Y) <= .35f && Math.Abs((a.Y + b.Y) * .5f - bottom) <= 4f))
        {
            return false;
        }

        doorway = new Doorway(new Vector3((a.X + b.X) * .5f, bottom, (a.Z + b.Z) * .5f), axis / width, width * .5f);
        return true;
    }

    internal Vector3 Center
    {
        get { return _center; }
    }

    internal Vector3 Axis
    {
        get { return _axis; }
    }

    internal float HalfWidth
    {
        get { return _halfWidth; }
    }

    internal float Side(Vector3 position)
    {
        return Vector3.Dot(position - _center, _normal);
    }

    internal bool Crossed(Vector3 position, int entrySide)
    {
        return entrySide * Side(position) < -.25f
            && Math.Abs(Vector3.Dot(position - _center, _axis)) <= _halfWidth + .4f
            && Math.Abs(position.Y - _center.Y) <= 1.2f;
    }

    internal float RouteDistance(IReadOnlyList<Vector3> corners, float limit)
    {
        float walked = 0f;
        for (int i = 1; i < corners.Count && walked <= limit; i++)
        {
            var a = corners[i - 1];
            var b = corners[i];
            float length = Vector3.Distance(a, b);
            float before = Side(a);
            float after = Side(b);
            if (before * after <= 0f && Math.Abs(before - after) > .001f)
            {
                float fraction = before / (before - after);
                var at = Vector3.Lerp(a, b, fraction);
                if (Math.Abs(at.Y - _center.Y) <= 1.2f && Math.Abs(Vector3.Dot(at - _center, _axis)) <= _halfWidth + .15f)
                {
                    float distance = walked + length * fraction;
                    return distance <= limit ? distance : float.PositiveInfinity;
                }
            }

            walked += length;
        }

        return float.PositiveInfinity;
    }
}

internal enum DoorTransitState
{
    Clear,
    Waiting,
    Interacting,
    Approaching,
    Slowing,
    Blocked,
}

internal struct DoorTransitProgress
{
    internal DoorTransitState State { get; private set; }

    internal bool CanRetry
    {
        get { return State == DoorTransitState.Slowing && _blocked >= .75f; }
    }

    internal bool Slow { get; private set; }
    internal bool StopSprint { get; private set; }

    private float _last;
    private float _blocked;
    private Vector3 _anchor;
    private bool _observed;

    internal void Observe(float time, Vector3 position, bool blocked, bool busy, bool interacting, bool close, float blockedLimit)
    {
        float delta = time - _last;
        if (
            !_observed
            || delta < 0f
            || delta > .5f
            || Vector3.DistanceSquared(_anchor, position) >= .04f
            || !blocked
            || busy
            || interacting
            || !close
        )
        {
            _anchor = position;
            _blocked = 0f;
        }
        else
        {
            _blocked += delta;
        }

        _last = time;
        _observed = true;
        State =
            interacting ? DoorTransitState.Interacting
            : busy ? DoorTransitState.Waiting
            : !blocked ? DoorTransitState.Clear
            : _blocked >= blockedLimit ? DoorTransitState.Blocked
            : close ? DoorTransitState.Slowing
            : DoorTransitState.Approaching;
        StopSprint = blocked && !busy && State != DoorTransitState.Blocked;
        Slow = close && StopSprint;
    }
}

// All actors share the probe budget on Unity's main thread. A queued ID does not keep a bot alive.
internal sealed class DoorTransitBudget
{
    private const double ProbesPerSecond = 120d;
    private const double QueueTimeout = 2d / 60d;
    private readonly List<(int id, double seen)> _waiting = [];
    private double _lastTime = double.NaN;
    private double _credit;
    private long _ticks;
    private long _costWindow = -1;

    internal bool TryBegin(double now, int id)
    {
        if (now != _lastTime)
        {
            double elapsed = now - _lastTime;
            if (double.IsNaN(_lastTime) || elapsed < 0d)
            {
                _waiting.Clear();
                _credit = 2d;
                _ticks = 0;
            }
            else
            {
                // At 30 Hz allow up to four cheap probes; never bank a raid hitch.
                double refill = elapsed * ProbesPerSecond;
                double capacity = Math.Clamp(refill, 2d, 4d);
                _credit = Math.Min(capacity, _credit + refill);
            }

            _lastTime = now;
            long window = (long)Math.Floor(now * 60d + 1e-8);
            if (window != _costWindow)
            {
                _costWindow = window;
                _ticks = 0;
            }

            for (int i = _waiting.Count - 1; i >= 0; i--)
            {
                if (now - _waiting[i].seen > QueueTimeout + 1e-8)
                {
                    _waiting.RemoveAt(i);
                }
            }
        }

        bool available = _credit >= 1d - 1e-8 && _ticks < Stopwatch.Frequency * .0005;
        if (_waiting.Count != 0 || !available)
        {
            int index = 0;
            while (index < _waiting.Count && _waiting[index].id != id)
            {
                index++;
            }

            if (index == _waiting.Count)
            {
                if (index >= 256)
                {
                    return false;
                }

                _waiting.Add((id, now));
            }
            else
            {
                _waiting[index] = (id, now);
            }

            if (index != 0 || !available)
            {
                return false;
            }

            _waiting.RemoveAt(0);
        }

        _credit -= 1d;
        return true;
    }

    internal void Charge(long ticks)
    {
        _ticks += ticks;
    }
}
