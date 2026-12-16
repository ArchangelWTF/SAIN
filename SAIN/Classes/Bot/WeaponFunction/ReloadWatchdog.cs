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
    private object operation;
    private object magazine;
    private double since;
    private double last;
    private int count;
    private int state;
    private bool attempted;

    internal bool Stalled(double now, object current, object mag, int rounds, int phase)
    {
        if (current == null || operation != current || magazine != mag || rounds != count || phase != state || now < last || now - last > 2)
        {
            operation = current;
            magazine = mag;
            count = rounds;
            state = phase;
            since = now;
            attempted = false;
        }
        last = now;
        if (current == null || attempted || now - since < 24)
        {
            return false;
        }
        attempted = true;
        return true;
    }
}
