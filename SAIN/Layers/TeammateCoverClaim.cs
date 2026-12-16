namespace SAIN.Layers;

// Each patient owns one claim. A guard that stops receiving decision ticks
// cannot retain the patient after a layer handoff, death, or raid teardown.
internal sealed class TeammateCoverClaim
{
    private string guard;
    private float refreshedAt;

    internal bool Available(string id, float now)
    {
        return guard == null || guard == id || now < refreshedAt || now - refreshedAt >= .65f;
    }

    internal bool Take(string id, float now)
    {
        if (id == null || !Available(id, now))
        {
            return false;
        }
        guard = id;
        refreshedAt = now;
        return true;
    }

    internal void Release(string id)
    {
        if (guard == id)
        {
            guard = null;
        }
    }
}
