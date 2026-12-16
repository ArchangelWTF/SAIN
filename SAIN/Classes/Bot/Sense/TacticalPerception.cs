using System;
using SAIN.Preset.Shared.GlobalSettings.Categories;

namespace SAIN.SAINComponent.Classes;

// COMET P04/P05, based on the zzap floor-hearing and close-detection rules.
internal static class TacticalPerception
{
    internal static float HearingRange(
        FloorHearingSettings settings,
        float range,
        float distance,
        float height,
        float environment,
        float occlusion,
        bool gunfire
    )
    {
        if (
            !settings.Enabled
            || !Positive(range)
            || !(distance >= 0f && distance <= range)
            || !(height >= settings.MinimumHeight)
            || float.IsInfinity(height)
            || !Positive(environment)
            || environment > 1f
            || !Positive(occlusion)
            || occlusion > 1f
        )
        {
            return range;
        }

        bool several = height >= 5.5f;
        float multiplier = gunfire
            ? (several ? settings.SeveralFloorsGunfire : settings.OneFloorGunfire)
            : (several ? settings.SeveralFloorsOther : settings.OneFloorOther);
        return range * multiplier;
    }

    internal static float SightModifier(CloseDetectionSettings settings, float native, float distance, float thirdParty, float unknown)
    {
        if (
            !settings.Enabled
            || settings.ReductionPercent <= 0f
            || !(distance >= 0f && distance < settings.StartDistance)
            || !Positive(native)
            || !Positive(thirdParty)
            || !Positive(unknown)
        )
        {
            return native;
        }

        double adjusted = native / ((double)thirdParty * unknown);
        if (distance < settings.FullDistance)
        {
            adjusted = Math.Min(1d, adjusted);
        }

        return (float)(native + (adjusted - native) * (settings.ReductionPercent / 100d));
    }

    private static bool Positive(float value)
    {
        return value > 0f && !float.IsInfinity(value);
    }
}
