namespace SAIN.SAINComponent.Classes.Tactics;

// A 35 m walking route can outlast the nominal 12 s. Only grant time while
// the bot is still closing on the assigned angle, never for pacing in place.
internal struct ApproachProgress
{
    private float _bestRemaining;
    private float _lastAdvance;

    internal bool Expired(float elapsed, float remaining, bool mayExtend)
    {
        if (_bestRemaining == 0f)
        {
            _bestRemaining = remaining;
        }
        else if (remaining <= _bestRemaining - .75f)
        {
            _bestRemaining = remaining;
            _lastAdvance = elapsed;
        }

        return elapsed > 12f && (!mayExtend || elapsed - _lastAdvance > 2f || elapsed > 20f);
    }
}

internal static class SquadApproachEnd
{
    internal static string ForContact(bool enabled, string expected, string current, bool visible)
    {
        if (!enabled)
        {
            return "disabled";
        }

        if (current == null || current != expected)
        {
            return "goalEnemyChanged";
        }

        return visible ? "enemySpotted" : null;
    }
}
