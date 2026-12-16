namespace SAIN.SAINComponent.Classes;

internal struct CancelledSurgeryReturn
{
    private object _operation;
    private object _originalItem;
    private bool _wasIdle;
    private float _last;
    private float _retryAt;
    private int _attempts;

    internal bool ShouldRetry(float now, object current, object held, object kit, bool idle)
    {
        if (current == null || held == null)
        {
            this = default;
            return false;
        }

        if (!ReferenceEquals(current, _operation) || !ReferenceEquals(held, _originalItem))
        {
            this = default;
            if (!ReferenceEquals(held, kit))
            {
                return false;
            }

            _operation = current;
            _originalItem = held;
        }

        // A gap in observation cannot count as time spent stuck. Allow native callbacks
        // to complete, then verify the hands again even if the first request was accepted.
        if (idle && (!_wasIdle || now < _last || now - _last > 1f))
        {
            float grace = now + 3f;
            if (grace > _retryAt || now < _last)
            {
                _retryAt = grace;
            }
        }

        _wasIdle = idle;
        _last = now;
        if (!idle || _attempts >= 2 || now < _retryAt)
        {
            return false;
        }

        _attempts++;
        _retryAt = now + 5f;
        return true;
    }
}

internal struct SurgeryHandsWatch
{
    private bool _observed;
    private bool _timing;
    private float _since;
    private float _last;

    internal bool Lost(float now, bool medical, bool restored)
    {
        if (medical)
        {
            _observed = true;
        }

        if (!_observed || medical || !restored)
        {
            _timing = false;
            return false;
        }

        if (!_timing || now < _last || now - _last > 1f)
        {
            _since = now;
        }

        _last = now;
        _timing = true;
        return now - _since >= 3f;
    }
}
