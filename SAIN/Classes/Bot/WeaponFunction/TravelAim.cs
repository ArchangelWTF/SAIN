using SAIN.Preset.Shared.GlobalSettings.Categories;

namespace SAIN.SAINComponent.Classes.WeaponFunction;

internal enum TravelAimRoute
{
    None,
    Cover,
    Retreat,
    Flee,
    Push,
}

internal sealed class TravelAim
{
    private string target;
    private TravelAimRoute route;
    private float last = -1;
    private float released = -1000;
    internal bool Active { get; private set; }

    internal void Release(float now)
    {
        if (Active)
        {
            released = now;
        }
        Active = false;
        target = null;
        route = TravelAimRoute.None;
    }

    internal bool Lower(
        TacticalTravelAimSettings settings,
        float now,
        bool nativeWantsAim,
        TravelAimRoute action,
        string opponent,
        bool safeToLower,
        float speed,
        float sinceShot
    )
    {
        bool allowed = action switch
        {
            TravelAimRoute.Cover => settings.Cover,
            TravelAimRoute.Retreat => settings.Retreat,
            TravelAimRoute.Flee => settings.Flee,
            TravelAimRoute.Push => settings.Push,
            _ => false,
        };
        if (
            !float.IsFinite(now)
            || now < 0
            || !float.IsFinite(speed)
            || !float.IsFinite(sinceShot)
            || !allowed
            || !settings.Enabled
            || !nativeWantsAim
            || !safeToLower
            || speed < .15f
            || sinceShot < settings.SinceShot
            || now < last
            || Active && (route != action || target != opponent)
        )
        {
            if (float.IsFinite(now))
            {
                if (now < last)
                {
                    released = now;
                }
                last = now;
                Release(now);
            }
            else
            {
                Release(last);
            }
            return false;
        }
        last = now;
        if (!Active && now - released < settings.Stability)
        {
            return false;
        }
        target = opponent;
        route = action;
        return Active = true;
    }
}
