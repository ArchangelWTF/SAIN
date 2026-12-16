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
    private float last = -1f;
    private float x;
    private float y;
    private float z;
    private float hold;
    private float stalled;
    private float moving;
    private bool priorOwned;
    internal CombatPlanSample Current { get; private set; }

    internal void Reset()
    {
        last = -1f;
        hold = stalled = moving = 0f;
        priorOwned = false;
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
        if (now < last)
        {
            Reset();
        }
        bool paused = pause.Length != 0;
        float dt = priorOwned && owned && !paused && last >= 0f && now - last <= 1f ? now - last : 0f;
        float dx = px - x;
        float dy = py - y;
        float dz = pz - z;
        float distance = last < 0f ? 0f : (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
        if (productive)
        {
            hold = 0f;
        }
        else if (holding || arrived)
        {
            hold += dt;
        }
        if (movement && !arrived)
        {
            moving += dt;
            stalled = distance > .05f ? 0f : stalled + dt;
        }
        else
        {
            stalled = 0f;
        }
        Current = new CombatPlanSample(
            paused ? "paused"
                : arrived ? "arrived"
                : owned ? "tracking"
                : "idle",
            pause,
            now,
            hold,
            stalled,
            moving,
            distance,
            productive
        );
        last = now;
        x = px;
        y = py;
        z = pz;
        priorOwned = owned && !paused;
    }
}
