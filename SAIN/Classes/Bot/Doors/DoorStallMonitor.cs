namespace SAIN.SAINComponent.Classes.Mover;

internal enum DoorObservation
{
    Waiting,
    Completed,
    Recovered,
    Stalled,
    Replan,
    Ended,
}

internal struct DoorStallMonitor
{
    private bool sampled;
    private bool requested;
    private float previous;
    private float angle;
    private float stableSince;

    internal void MarkRequested()
    {
        requested = true;
    }

    internal DoorObservation Sample(
        float started,
        float now,
        float currentAngle,
        bool coherent,
        bool enabled,
        bool busy,
        bool safe,
        float sampleInterval,
        float suspicionDelay,
        float stableDuration,
        float uncertainty,
        float animationGrace
    )
    {
        if (!float.IsFinite(now) || !float.IsFinite(currentAngle) || now < started || (sampled && now < previous))
        {
            return DoorObservation.Ended;
        }
        if (coherent)
        {
            return requested ? DoorObservation.Recovered : DoorObservation.Completed;
        }
        if (!enabled || requested)
        {
            return DoorObservation.Ended;
        }
        if (!sampled || now - previous > sampleInterval * 2 + .05f || System.Math.Abs(DoorMotion.Delta(angle, currentAngle)) > .1)
        {
            stableSince = now;
        }
        sampled = true;
        previous = now;
        angle = currentAngle;
        if (!busy && safe && now - started >= suspicionDelay && now - stableSince >= stableDuration)
        {
            return DoorObservation.Stalled;
        }
        return now - started >= uncertainty + (busy ? animationGrace : 0) ? DoorObservation.Replan : DoorObservation.Waiting;
    }
}
