using System;
using SAIN.Preset.Shared.GlobalSettings.Categories;

namespace SAIN.Classes.Bot.Sense.Hearing;

internal static class HearingTiming
{
    // Resolve once on reception. A later target change must not reclassify a queued sound.
    internal static float Reaction(HearingDelaySettings delay, string active, string source, bool known, Func<float, float, float> sample)
    {
        float seconds =
            active == null ? delay.AtPeace
            : active == source ? delay.ActiveEnemy
            : known ? delay.OtherEnemy_Known
            : delay.OtherEnemy_Unknown;
        seconds = Bound(seconds, 1f, .2f);
        if (seconds == 0f)
        {
            return 0f;
        }

        float low = Bound(delay.RandomizationMin, 3f, 1f);
        float high = Bound(delay.RandomizationMax, 3f, 1f);
        if (low > high)
        {
            (low, high) = (high, low);
        }

        return seconds * (low == high ? low : sample(low, high));
    }

    internal static float FlyByFactor(float lastAudibleShot, float shotTime, float unheardFactor)
    {
        return Math.Abs(lastAudibleShot - shotTime) <= .03f ? 1f : unheardFactor;
    }

    private static float Bound(float value, float maximum, float fallback)
    {
        return float.IsFinite(value) ? Math.Clamp(value, 0f, maximum) : fallback;
    }
}
