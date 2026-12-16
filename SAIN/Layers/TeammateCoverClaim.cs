namespace SAIN.Layers;

// Each patient owns one claim. A guard that stops receiving decision ticks
// cannot retain the patient after a layer handoff, death, or raid teardown.
internal sealed class TeammateCoverClaim
{
    private string _guard;
    private float _refreshedAt;

    internal bool Available(string id, float now)
    {
        return _guard == null || _guard == id || now < _refreshedAt || now - _refreshedAt >= .65f;
    }

    internal bool Take(string id, float now)
    {
        if (id == null || !Available(id, now))
        {
            return false;
        }

        _guard = id;
        _refreshedAt = now;
        return true;
    }

    internal void Release(string id)
    {
        if (_guard == id)
        {
            _guard = null;
        }
    }
}
