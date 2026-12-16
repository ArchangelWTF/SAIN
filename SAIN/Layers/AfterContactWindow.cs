namespace SAIN.Layers;

internal sealed class AfterContactWindow
{
    private float lastFight = float.NegativeInfinity;
    private float combatSince;
    private float watchUntil;
    private bool inCombat;
    private bool armed;
    private bool active;
    private bool finished;
    private bool inspect;

    internal void ObserveCombat(float now)
    {
        if (!inCombat)
        {
            combatSince = now;
        }
        lastFight = now;
        inCombat = true;
        armed = now - combatSince >= 1.5f;
        active = finished = false;
    }

    internal void LeaveCombat()
    {
        inCombat = false;
    }

    internal bool Available(float now, bool medical, bool heard)
    {
        return !finished && (armed || active) && now >= lastFight && now - lastFight < 60f && (now - lastFight < 14f || medical || heard);
    }

    internal bool Started
    {
        get { return active; }
    }

    internal void Begin(float now, string personality, float distance, bool injured, float roll, float watch)
    {
        active = true;
        watchUntil = now + watch;
        int chance = personality switch
        {
            "Wreckless" => 85,
            "GigaChad" => 80,
            "Chad" => 65,
            "Timmy" => 30,
            "Rat" or "SnappingTurtle" => 10,
            "Coward" => 0,
            _ => 40,
        };
        inspect = distance > 4f && distance < 40f && roll < chance * (injured ? .2f : 1f);
    }

    internal void Hear(float now)
    {
        inspect = false;
        watchUntil = System.Math.Max(watchUntil, now + 3f);
    }

    internal bool Watching(float now)
    {
        return now <= watchUntil;
    }

    internal void RenewWatch(float now, float duration)
    {
        watchUntil = now + duration;
    }

    internal bool Inspect
    {
        get { return inspect; }
    }

    internal void Finish()
    {
        finished = true;
        active = inspect = false;
    }

    internal static bool Reload(int loaded, int capacity)
    {
        return capacity > 0 && loaded < .7 * capacity;
    }

    internal static bool Regroup(float distanceSquared)
    {
        return distanceSquared > 625f;
    }
}
