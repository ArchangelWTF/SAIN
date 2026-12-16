using System;

namespace SAIN.SAINComponent.Classes.Mover;

internal struct MovementSampleClock
{
    private bool sampled;
    private double last;

    internal float Elapsed(double now)
    {
        if (!double.IsFinite(now))
        {
            sampled = false;
            return 0f;
        }
        float elapsed = sampled ? (float)Math.Min(.25, Math.Max(0, now - last)) : 0f;
        sampled = true;
        last = now;
        return elapsed;
    }
}
