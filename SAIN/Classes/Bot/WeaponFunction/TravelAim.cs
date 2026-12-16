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
    private string _target;
    private TravelAimRoute _route;
    private float _last = -1;
    private float _released = -1000;

    internal bool Active { get; private set; }

    internal void Release(float now)
    {
        if (Active)
        {
            _released = now;
        }

        Active = false;
        _target = null;
        _route = TravelAimRoute.None;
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
            || now < _last
            || Active && (_route != action || _target != opponent)
        )
        {
            if (float.IsFinite(now))
            {
                if (now < _last)
                {
                    _released = now;
                }

                _last = now;
                Release(now);
            }
            else
            {
                Release(_last);
            }

            return false;
        }

        _last = now;
        if (!Active && now - _released < settings.Stability)
        {
            return false;
        }

        _target = opponent;
        _route = action;
        return Active = true;
    }
}
