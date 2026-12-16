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
    private bool _sampled;
    private bool _requested;
    private float _previous;
    private float _angle;
    private float _stableSince;

    internal void MarkRequested()
    {
        _requested = true;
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
        if (!float.IsFinite(now) || !float.IsFinite(currentAngle) || now < started || (_sampled && now < _previous))
        {
            return DoorObservation.Ended;
        }

        if (coherent)
        {
            return _requested ? DoorObservation.Recovered : DoorObservation.Completed;
        }

        if (!enabled || _requested)
        {
            return DoorObservation.Ended;
        }

        if (!_sampled || now - _previous > sampleInterval * 2 + .05f || System.Math.Abs(DoorMotion.Delta(_angle, currentAngle)) > .1)
        {
            _stableSince = now;
        }

        _sampled = true;
        _previous = now;
        _angle = currentAngle;
        if (!busy && safe && now - started >= suspicionDelay && now - _stableSince >= stableDuration)
        {
            return DoorObservation.Stalled;
        }

        return now - started >= uncertainty + (busy ? animationGrace : 0) ? DoorObservation.Replan : DoorObservation.Waiting;
    }
}
