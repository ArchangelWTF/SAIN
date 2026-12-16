using System;

namespace SAIN.SAINComponent.Classes.Decision;

public readonly struct CombatPlanSample
{
    public readonly string State;
    public readonly string Pause;
    public readonly float At;
    public readonly float HoldSeconds;
    public readonly float StalledSeconds;
    public readonly float MovementSeconds;
    public readonly float ProgressMeters;
    public readonly bool Productive;

    internal CombatPlanSample(string state, string pause, float now, float hold, float stalled, float moving, float meters, bool productive)
    {
        State = state;
        Pause = pause;
        At = now;
        HoldSeconds = hold;
        StalledSeconds = stalled;
        MovementSeconds = moving;
        ProgressMeters = meters;
        Productive = productive;
    }
}

internal sealed class CombatPlanProgress
{
    private float _last = -1f;
    private float _anchorX;
    private float _anchorY;
    private float _anchorZ;
    private float _hold;
    private float _stalled;
    private float _moving;
    private bool _priorOwned;

    internal CombatPlanSample Current { get; private set; }

    internal void Reset()
    {
        _last = -1f;
        _hold = _stalled = _moving = 0f;
        _priorOwned = false;
        Current = default;
    }

    internal void Observe(
        float now,
        float px,
        float py,
        float pz,
        bool owned,
        bool movement,
        bool holding,
        bool arrived,
        bool productive,
        string pause
    )
    {
        if (
            float.IsNaN(now)
            || float.IsNaN(px)
            || float.IsNaN(py)
            || float.IsNaN(pz)
            || float.IsInfinity(now)
            || float.IsInfinity(px)
            || float.IsInfinity(py)
            || float.IsInfinity(pz)
        )
        {
            Reset();
            return;
        }

        if (now < _last)
        {
            Reset();
        }

        bool paused = pause.Length != 0;
        float dt = _priorOwned && owned && !paused && _last >= 0f && now - _last <= 1f ? now - _last : 0f;
        float dx = px - _anchorX;
        float dy = py - _anchorY;
        float dz = pz - _anchorZ;
        float distance = _last < 0f ? 0f : (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
        if (productive)
        {
            _hold = 0f;
        }
        else if (holding || arrived)
        {
            _hold += dt;
        }

        if (movement && !arrived)
        {
            _moving += dt;
            _stalled = distance > .05f ? 0f : _stalled + dt;
        }
        else
        {
            _stalled = 0f;
        }

        Current = new CombatPlanSample(
            paused ? "paused"
                : arrived ? "arrived"
                : owned ? "tracking"
                : "idle",
            pause,
            now,
            _hold,
            _stalled,
            _moving,
            distance,
            productive
        );
        _last = now;
        _anchorX = px;
        _anchorY = py;
        _anchorZ = pz;
        _priorOwned = owned && !paused;
    }
}
