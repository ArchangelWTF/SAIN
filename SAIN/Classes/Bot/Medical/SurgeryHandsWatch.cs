namespace SAIN.SAINComponent.Classes;

internal struct CancelledSurgeryReturn
{
    private object operation;
    private object originalItem;
    private bool wasIdle;
    private float last;
    private float retryAt;
    private int attempts;

    internal bool ShouldRetry(float now, object current, object held, object kit, bool idle)
    {
        if (current == null || held == null)
        {
            this = default;
            return false;
        }
        if (!ReferenceEquals(current, operation) || !ReferenceEquals(held, originalItem))
        {
            this = default;
            if (!ReferenceEquals(held, kit))
            {
                return false;
            }
            operation = current;
            originalItem = held;
        }
        // A gap in observation cannot count as time spent stuck. Allow native callbacks
        // to complete, then verify the hands again even if the first request was accepted.
        if (idle && (!wasIdle || now < last || now - last > 1f))
        {
            float grace = now + 3f;
            if (grace > retryAt || now < last)
            {
                retryAt = grace;
            }
        }
        wasIdle = idle;
        last = now;
        if (!idle || attempts >= 2 || now < retryAt)
        {
            return false;
        }
        attempts++;
        retryAt = now + 5f;
        return true;
    }
}

internal struct SurgeryHandsWatch
{
    private bool observed;
    private bool timing;
    private float since;
    private float last;

    internal bool Lost(float now, bool medical, bool restored)
    {
        if (medical)
        {
            observed = true;
        }
        if (!observed || medical || !restored)
        {
            timing = false;
            return false;
        }
        if (!timing || now < last || now - last > 1f)
        {
            since = now;
        }
        last = now;
        timing = true;
        return now - since >= 3f;
    }
}
