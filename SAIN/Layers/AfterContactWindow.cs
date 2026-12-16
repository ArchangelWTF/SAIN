namespace SAIN.Layers;

internal sealed class AfterContactWindow
{
    private float _lastFight = float.NegativeInfinity;
    private float _combatSince;
    private float _watchUntil;
    private bool _inCombat;
    private bool _armed;
    private bool _active;
    private bool _finished;
    private bool _inspect;

    internal void ObserveCombat(float now)
    {
        if (!_inCombat)
        {
            _combatSince = now;
        }

        _lastFight = now;
        _inCombat = true;
        _armed = now - _combatSince >= 1.5f;
        _active = _finished = false;
    }

    internal void LeaveCombat()
    {
        _inCombat = false;
    }

    internal bool Available(float now, bool medical, bool heard)
    {
        return !_finished
            && (_armed || _active)
            && now >= _lastFight
            && now - _lastFight < 60f
            && (now - _lastFight < 14f || medical || heard);
    }

    internal bool Started
    {
        get { return _active; }
    }

    internal void Begin(float now, string personality, float distance, bool injured, float roll, float watch)
    {
        _active = true;
        _watchUntil = now + watch;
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
        _inspect = distance > 4f && distance < 40f && roll < chance * (injured ? .2f : 1f);
    }

    internal void Hear(float now)
    {
        _inspect = false;
        _watchUntil = System.Math.Max(_watchUntil, now + 3f);
    }

    internal bool Watching(float now)
    {
        return now <= _watchUntil;
    }

    internal void RenewWatch(float now, float duration)
    {
        _watchUntil = now + duration;
    }

    internal bool Inspect
    {
        get { return _inspect; }
    }

    internal void Finish()
    {
        _finished = true;
        _active = _inspect = false;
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
