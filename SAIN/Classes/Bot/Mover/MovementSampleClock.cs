using System;

namespace SAIN.SAINComponent.Classes.Mover;

internal struct MovementSampleClock
{
    private bool _sampled;
    private double _last;

    internal float Elapsed(double now)
    {
        if (!double.IsFinite(now))
        {
            _sampled = false;
            return 0f;
        }

        float elapsed = _sampled ? (float)Math.Min(.25, Math.Max(0, now - _last)) : 0f;
        _sampled = true;
        _last = now;
        return elapsed;
    }
}
