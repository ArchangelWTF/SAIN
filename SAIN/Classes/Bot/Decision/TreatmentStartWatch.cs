namespace SAIN.SAINComponent.Classes.Decision;

// Only time requests that have not reached the hands. A different combat decision
// can reset the shared decision clock without starting the requested treatment.
internal sealed class TreatmentStartWatch
{
    private float _started;
    private float _nextAid;
    private float _nextSurgery;
    private bool _pending;
    private bool _surgery;

    internal bool Started { get; private set; }

    internal static string Blocker(bool surgery, bool handsFree, bool safe, bool atCover, bool areaClear)
    {
        if (!handsFree)
        {
            return "hands";
        }

        if (!safe || surgery && !atCover)
        {
            return "shelter";
        }

        return surgery && !areaClear ? "unsafe area" : null;
    }

    internal bool Ready(float now, bool operation)
    {
        return now >= (operation ? _nextSurgery : _nextAid);
    }

    internal void Begin(float now, bool operation)
    {
        Started = false;
        _started = now;
        _surgery = operation;
        _pending = true;
    }

    internal bool TimedOut(float now, bool operation, bool hands)
    {
        if (!_pending || _surgery != operation)
        {
            return false;
        }

        if (hands || now < _started)
        {
            Started = hands;
            _pending = false;
            return false;
        }

        if (now - _started < (operation ? 4f : 2f))
        {
            return false;
        }

        _pending = false;
        if (operation)
        {
            _nextSurgery = now + 8f;
        }
        else
        {
            _nextAid = now + 3f;
        }

        return true;
    }
}
