using System;
using SAIN.Preset.Shared.GlobalSettings.Categories;

namespace SAIN.SAINComponent.Classes.WeaponFunction;

internal sealed class DeviceCommandClock
{
    private bool target, initialized, pending;
    private double requestedAt, retryAt, nextCommand;
    private int failures, pauses;

    internal void Suspend() => pending = false;

    internal bool ShouldSend(bool desired, bool observed, double now, TacticalDeviceSettings settings)
    {
        if (!initialized || target != desired)
        {
            initialized = true;
            target = desired;
            pending = false;
            failures = pauses = 0;
            retryAt = 0;
        }
        if (desired == observed)
        {
            pending = false;
            failures = pauses = 0;
            retryAt = 0;
            return false;
        }
        if (pending)
        {
            if (now - requestedAt < settings.ConfirmationTimeout) return false;
            pending = false;
            if (++failures >= settings.AttemptsBeforePause)
            {
                retryAt = now + Math.Min(settings.MaximumPause, settings.InitialPause * Math.Pow(2, Math.Min(pauses++, 10)));
                failures = 0;
            }
        }
        return now >= nextCommand && now >= retryAt;
    }

    internal void Sent(double now, TacticalDeviceSettings settings)
    {
        pending = true;
        requestedAt = now;
        nextCommand = now + settings.CommandInterval;
    }
}

// Keep the spacing across ambush, rest and ordinary light control handoffs.
internal sealed class DeviceTransition
{
    private double last = double.NegativeInfinity;
    private bool previous;
    internal bool Allow(bool active, double now) =>
        now < last || now - last >= (active != previous ? 1.5 : .5);
    internal void Sent(bool active, double now) { previous = active; last = now; }
}
