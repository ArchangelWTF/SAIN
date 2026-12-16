using SAIN.Preset.Shared.GlobalSettings.Categories;

namespace SAIN.SAINComponent.Classes.WeaponFunction;

internal sealed class LightDiscipline
{
    private float _restStart = -1;
    private float _nextRest;
    private float _last = -1;

    internal static bool StayDark(
        TacticalDeviceSettings settings,
        bool known,
        bool visible,
        bool searching,
        float age,
        float distance,
        float speed
    )
    {
        return settings.StayDark
            && known
            && !visible
            && !searching
            && age >= 0
            && age < settings.ContactLifetime
            && distance >= 0
            && distance < settings.ContactRange
            && speed >= 0
            && speed < settings.HoldSpeed;
    }

    internal bool RestDue(TacticalDeviceSettings settings, float now, bool eligible, float speed)
    {
        if (now < _last)
        {
            _nextRest = 0;
        }

        if (now < _last || !float.IsFinite(now) || now < 0)
        {
            Release();
        }

        _last = now;
        if (!float.IsFinite(now) || now < 0 || !eligible || !settings.RestLights || !(speed >= 0 && speed <= settings.RestSpeed))
        {
            _restStart = -1;
            return false;
        }

        if (_restStart < 0)
        {
            _restStart = now;
        }

        if (now - _restStart <= settings.RestDelay || now < _nextRest)
        {
            return false;
        }

        _nextRest = now + settings.RestInterval;
        return true;
    }

    private float _holdUntil = -1;

    // A walking animation crosses HoldSpeed repeatedly. Keep the lights off until movement
    // is sustained, but release the hold immediately when combat or search takes over.
    internal bool HoldDark(
        TacticalDeviceSettings settings,
        float now,
        bool known,
        bool visible,
        bool searching,
        float age,
        float distance,
        float speed
    )
    {
        if (
            !float.IsFinite(now)
            || now < 0
            || !float.IsFinite(speed)
            || speed < 0
            || !StayDark(settings, known, visible, searching, age, distance, 0)
        )
        {
            _holdUntil = -1;
            return false;
        }

        if (speed < settings.HoldSpeed)
        {
            _holdUntil = now + .6f;
        }

        return now < _holdUntil;
    }

    internal void Release()
    {
        _restStart = _holdUntil = -1;
    }
}
