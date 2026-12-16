using System;
using SAIN.Preset.Shared.GlobalSettings.Categories;

namespace SAIN.Classes.Bot.Sense.Hearing;

internal enum GunfireResponse
{
    Native,
    Search,
    Glance,
    Ignore,
}

// COMET P03 (zzap). The listener owns the two timers. Inputs arrive after the native hearing test.
internal sealed class DistantGunfireReaction
{
    private float nextLook;
    private float nextSearch;
    private float lastTime;

    internal GunfireResponse Decide(
        HearingSettings settings,
        float now,
        float emission,
        float distance,
        float near,
        float shotAt,
        float hit,
        bool busy,
        bool chases,
        bool canLook
    )
    {
        if (!float.IsFinite(now) || !float.IsFinite(emission) || !float.IsFinite(distance) || distance < 0 || emission > now)
        {
            return GunfireResponse.Native;
        }
        if (now < lastTime)
        {
            lastTime = nextSearch = nextLook = now;
            return GunfireResponse.Native;
        }
        lastTime = now;
        if (
            distance <= (float.IsFinite(near) ? near : 100f)
            || Recent(now, shotAt, settings.IncomingGunfireMemory)
            || Recent(now, hit, settings.IncomingGunfireMemory)
        )
        {
            return GunfireResponse.Search;
        }
        if (busy || distance > settings.GunfireInterestDistance)
        {
            return GunfireResponse.Ignore;
        }
        if (chases && settings.AllowDistantGunfireSearch && now >= nextSearch)
        {
            nextSearch = now + Math.Clamp(settings.GunfireSearchInterval, 15f, 300f);
            return GunfireResponse.Search;
        }
        if (!canLook || now < nextLook)
        {
            return GunfireResponse.Ignore;
        }
        nextLook = now + Math.Clamp(settings.GunfireLookInterval, 3f, 60f);
        return GunfireResponse.Glance;
    }

    private static bool Recent(float now, float at, float duration)
    {
        return at > 0 && at <= now && now - at < duration;
    }
}
