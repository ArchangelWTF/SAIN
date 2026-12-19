using System;

namespace SAIN.Helpers;

internal static class BotFrameTiming
{
    internal const float ReferenceStep = 1f / 60f;

    // Preserve the fraction of the remaining error removed by one 60 Hz update.
    internal static float Blend(float fraction, float elapsed)
    {
        if (elapsed <= 0f || fraction <= 0f)
        {
            return 0f;
        }

        if (fraction >= 1f)
        {
            return 1f;
        }

        if (elapsed == ReferenceStep)
        {
            return fraction;
        }

        return (float)(1d - Math.Pow(1d - fraction, elapsed * 60d));
    }

    internal static float SmoothMovement(float sample, float previous, float previousWeight, float elapsed)
    {
        return previous + (sample - previous) * Blend(1f - previousWeight, elapsed);
    }
}

// One clock per observer/target pair. The polling deadline is not a sample timestamp.
internal struct EnemyLookClock(float firstCheck)
{
    private float _next = firstCheck;
    private float _last;
    private bool _active;
    private bool _inView;

    internal readonly bool IsDue(float now) => now > _next || now < _last;

    internal float Sample(float now, float interval, bool active, bool inView)
    {
        // A scheduled long-range check can legitimately take over 250 ms.
        // Only time beyond its deadline counts towards the stale-sample limit.
        const float maxLateness = 0.25f;
        bool continuous = active && _active && now > _last && now - _next <= maxLateness;
        // Do not credit time behind cover on first exposure. While hidden,
        // keep passing elapsed time so EFT can decay its visibility levels.
        float delta = continuous && (!inView || _inView) ? now - _last : 0f;
        _next = now + interval;
        _last = now;
        _active = active;
        _inView = inView;
        return delta;
    }
}

internal struct VisionSweepClock(double start)
{
    internal const double Interval = 1d / 20d;
    private double _next = start + Interval;

    internal bool TryStart(double now, out double sweepTime)
    {
        sweepTime = _next;
        if (now + 1e-8 < _next)
        {
            return false;
        }

        // Evaluate each enemy on the same game-time grid, even if a frame arrives late.
        // After a hitch, skip missed sweeps instead of issuing a burst of raycasts.
        if (now + 1e-8 >= _next + Interval)
        {
            sweepTime = now;
        }

        _next = sweepTime + Interval;
        return true;
    }
}

// Incremental geometry searches historically examined one candidate per frame at 60 FPS.
internal struct CandidateProbeClock
{
    private long _lastSlot;
    private bool _started;

    internal int Take(double now)
    {
        long slot = (long)Math.Floor(now * 60d + 1e-8);
        int count = _started && slot >= _lastSlot ? (int)Math.Min(2L, slot - _lastSlot) : 1;
        _lastSlot = slot;
        _started = true;
        return count;
    }
}
