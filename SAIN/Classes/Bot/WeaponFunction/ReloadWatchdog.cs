namespace SAIN.SAINComponent.Classes.WeaponFunction;

internal sealed class ReloadWatchdog
{
    private double _started = double.NaN, _last = double.NaN;

    internal bool IsStale(double now, bool flagged, bool nativeReload, float timeout)
    {
        if (!flagged || !double.IsFinite(now))
        {
            _started = _last = double.NaN;
            return false;
        }
        if (double.IsNaN(_started) || now < _last) _started = now;
        _last = now;
        return !nativeReload && now - _started >= timeout;
    }
}
