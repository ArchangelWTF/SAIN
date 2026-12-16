using System;
using SAIN.Preset.Shared.GlobalSettings.Categories;

namespace SAIN.Classes.Bot.Sense.Hearing;

// zzap fbb86b83 added AI movement sounds. COMET P01 supplies the gait and listener rules.
internal static class FootstepAudibility
{
    internal static float Range(MovementHearingSettings settings, bool sprint, bool crouch, bool covert, float speed, float maxSpeed)
    {
        if (sprint)
        {
            return settings.SprintRangeMeters;
        }

        if (crouch || covert || (speed > 0f && speed <= maxSpeed * .25f))
        {
            return settings.QuietRangeMeters;
        }

        return settings.WalkRangeMeters;
    }

    internal static float Listener(bool headset, bool helmet, bool dying, bool sprint, bool breathing)
    {
        return (headset ? 1f : .6f) * (helmet ? .8f : 1f) * (dying ? .8f : 1f) * (sprint ? .85f : 1f) * (breathing ? .65f : 1f);
    }

    internal static float Environment(bool differentEnvironment, bool differentBunker, bool differentDepth)
    {
        return (differentEnvironment ? .7f : 1f)
            * (
                differentBunker ? .2f
                : differentDepth ? .66f
                : 1f
            );
    }

    internal static float Chance(float distance, float range, bool headset)
    {
        if (!(range > 0f && !float.IsInfinity(range) && distance >= 0f && distance <= range))
        {
            return 0f;
        }

        float near = headset ? 1f : .25f;
        if (distance <= near)
        {
            return 1f;
        }

        float far = Math.Max(range, headset ? 70f : 40f);
        return Math.Max(.01f, 1f - (distance - near) / (far - near));
    }
}

internal struct MovementSoundStamp
{
    private float _lastEvent;
    private bool _recorded;
    private bool _added;

    internal bool Accept(float time, bool supplement, float interval)
    {
        if (_recorded && (_added || supplement) && Math.Abs(time - _lastEvent) < interval - .00001f)
        {
            return false;
        }

        _recorded = true;
        _added = supplement;
        _lastEvent = time;
        return true;
    }
}
