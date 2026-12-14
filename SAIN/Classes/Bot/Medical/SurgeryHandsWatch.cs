namespace SAIN.SAINComponent.Classes;

internal struct SurgeryHandsWatch
{
    private bool observed, timing;
    private float since, last;

    internal bool Lost(float now, bool medical, bool restored)
    {
        if (medical) observed = true;
        if (!observed || medical || !restored)
        {
            timing = false;
            return false;
        }
        if (!timing || now < last || now - last > 1f) since = now;
        last = now;
        timing = true;
        return now - since >= 3f;
    }
}
