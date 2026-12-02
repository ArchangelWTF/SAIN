using System;

namespace SAIN.SAINComponent.Classes.Mover;

// COMET D15. The native animation, recovered hands and actual position are independent evidence.
internal sealed class DoorEntryAttempt(float now, float crossingLimit)
{
    internal enum Stage { Approaching, Interacting, Crossing, Completed, Ended }
    internal Stage Phase { get; private set; } = Stage.Approaching;
    internal bool OwnBreach { get; private set; }
    internal bool Crossed { get; private set; }
    internal string Result { get; private set; } = "entry-selected";
    internal readonly float Deadline = now + 3f + 8f + crossingLimit;
    private float _phaseUntil = now + 3f;
    private float _last = now;

    internal bool Tick(float time)
    {
        if (Phase is Stage.Ended or Stage.Completed) return false;
        if (!float.IsFinite(time) || time < _last) return End("entry-invalid-clock");
        _last = time;
        if (time >= Deadline) return End("entry-original-budget-ended");
        if (time < _phaseUntil) return true;
        return End(Phase switch
        {
            Stage.Approaching => "entry-approach-timeout",
            Stage.Interacting => "entry-native-interaction-timeout",
            _ => "entry-crossing-timeout",
        });
    }

    internal bool Request(float time)
    {
        if (!Tick(time) || Phase != Stage.Approaching) return false;
        Phase = Stage.Interacting;
        _phaseUntil = time + 8f;
        Result = "entry-native-kick-requested";
        return true;
    }

    internal void Breached(float time)
    {
        if (!Tick(time) || Phase != Stage.Interacting) return;
        OwnBreach = true;
        Result = "entry-native-breach-observed";
    }

    internal void Opened(float time, bool recovered)
    {
        if (!Tick(time)) return;
        if (!OwnBreach) { End("entry-door-opened-by-other"); return; }
        if (!recovered || Phase != Stage.Interacting) return;
        Phase = Stage.Crossing;
        _phaseUntil = Math.Min(Deadline, time + crossingLimit);
        Result = "entry-crossing";
    }

    internal void Movement(float time, bool crossed, bool arrived)
    {
        if (!Tick(time) || Phase != Stage.Crossing) return;
        Crossed |= crossed;
        if (!Crossed || !arrived) return;
        Phase = Stage.Completed;
        Result = "entry-crossing-completed";
    }

    internal bool End(string reason)
    {
        Phase = Stage.Ended;
        Result = reason;
        return false;
    }
}
