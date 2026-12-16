namespace SAIN.SAINComponent.Classes.WeaponFunction;

internal sealed class ReloadWatchdog
{
    private double _started = double.NaN;
    private double _last = double.NaN;

    internal bool IsStale(double now, bool flagged, bool nativeReload, float timeout)
    {
        if (!flagged || !double.IsFinite(now))
        {
            _started = _last = double.NaN;
            return false;
        }

        if (double.IsNaN(_started) || now < _last)
        {
            _started = now;
        }

        _last = now;
        return !nativeReload && now - _started >= timeout;
    }
}

// A dropped completion callback can also strand the hands themselves in one
// external reload. Give EFT one chance to finish that exact operation.
internal sealed class MagazineProgress
{
    private object _operation;
    private object _magazine;
    private double _since;
    private double _last;
    private int _count;
    private int _state;
    private bool _attempted;

    internal bool Stalled(double now, object current, object mag, int rounds, int phase)
    {
        if (
            current == null
            || _operation != current
            || _magazine != mag
            || rounds != _count
            || phase != _state
            || now < _last
            || now - _last > 2
        )
        {
            _operation = current;
            _magazine = mag;
            _count = rounds;
            _state = phase;
            _since = now;
            _attempted = false;
        }

        _last = now;
        if (current == null || _attempted || now - _since < 24)
        {
            return false;
        }

        _attempted = true;
        return true;
    }
}
