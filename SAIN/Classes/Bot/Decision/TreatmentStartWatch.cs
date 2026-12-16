namespace SAIN.SAINComponent.Classes.Decision;

// Only time requests that have not reached the hands. A different combat decision
// can reset the shared decision clock without starting the requested treatment.
internal sealed class TreatmentStartWatch
{
    private float started;
    private float nextAid;
    private float nextSurgery;
    private bool pending;
    private bool surgery;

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
        return now >= (operation ? nextSurgery : nextAid);
    }

    internal void Begin(float now, bool operation)
    {
        Started = false;
        started = now;
        surgery = operation;
        pending = true;
    }

    internal bool TimedOut(float now, bool operation, bool hands)
    {
        if (!pending || surgery != operation)
        {
            return false;
        }
        if (hands || now < started)
        {
            Started = hands;
            pending = false;
            return false;
        }
        if (now - started < (operation ? 4f : 2f))
        {
            return false;
        }
        pending = false;
        if (operation)
        {
            nextSurgery = now + 8f;
        }
        else
        {
            nextAid = now + 3f;
        }
        return true;
    }
}
