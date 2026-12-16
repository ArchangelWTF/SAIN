using System;

namespace SAIN.SAINComponent.Classes.Tactics;

// A successful EFT hands callback is possible even for a cancelled consumable.
internal sealed class DoorMedicalReceipt(float? initialResource)
{
    internal bool Consumed { get; private set; }

    internal bool CallbackFinished;
    internal bool StopRequested;
    internal bool HandedOff;

    internal bool YieldToNativeTreatment(bool medicalPriority)
    {
        HandedOff |= medicalPriority || Consumed;
        return HandedOff;
    }

    internal void Observe(float? resource, bool removed)
    {
        Consumed |=
            removed
            || initialResource is float initial
                && resource is float current
                && float.IsFinite(initial)
                && float.IsFinite(current)
                && current >= 0f
                && current < initial - .001f;
    }

    internal float? RestoreDelay(
        float before,
        float current,
        float stoppedAt,
        float nativeDelay,
        bool sameNativeUse,
        bool medicalPriority,
        bool terminalCallback = false
    )
    {
        if (
            !StopRequested
            || HandedOff
            || Consumed
            || !sameNativeUse
            || medicalPriority
            || CallbackFinished != terminalCallback
            || !float.IsFinite(before)
            || !float.IsFinite(current)
            || !float.IsFinite(stoppedAt)
            || !float.IsFinite(nativeDelay)
            || nativeDelay < 0
            || Math.Abs(current - (stoppedAt + nativeDelay)) > .02f
        )
        {
            return null;
        }

        return Math.Min(current, Math.Max(before, stoppedAt + .5f));
    }
}
