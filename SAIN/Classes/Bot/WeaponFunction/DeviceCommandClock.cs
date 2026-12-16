using System;
using SAIN.Preset.Shared.GlobalSettings.Categories;

namespace SAIN.SAINComponent.Classes.WeaponFunction;

internal sealed class DeviceCommandClock
{
    private bool target;
    private bool initialized;
    private bool pending;
    private double requestedAt;
    private double retryAt;
    private double nextCommand;
    private int failures;
    private int pauses;

    private double lastConfirmed = double.NegativeInfinity;
    private int repeatedOverrides;
    private double matchingSince = double.NaN;
    private double overriddenUntil = double.NegativeInfinity;
    internal bool Yielding { get; private set; }

    internal void Confirmed(double now)
    {
        pending = false;
        // Another controller can immediately undo a successful command.
        // Yield on repeated conflicts, even if every request was accepted.
        // A successful probe after the pause does not prove that the other
        // controller relinquished the device. Wait for a sustained match.
        repeatedOverrides =
            target && repeatedOverrides >= 1 ? 2
            : now >= lastConfirmed && now - lastConfirmed <= 8 ? repeatedOverrides + 1
            : 0;
        matchingSince = now;
        lastConfirmed = now;
    }

    internal void Suspend()
    {
        pending = false;
        matchingSince = double.NaN;
    }

    internal bool ShouldSend(bool desired, bool observed, double now, TacticalDeviceSettings settings)
    {
        // A short ambush can request OFF while another owner has already
        // switched this device off. Keep the conflict across that handoff.
        if (now < lastConfirmed)
        {
            overriddenUntil = double.NegativeInfinity;
        }
        if (!initialized || target != desired || now < lastConfirmed)
        {
            initialized = true;
            target = desired;
            Yielding = false;
            matchingSince = double.NaN;
            lastConfirmed = double.NegativeInfinity;
            repeatedOverrides = 0;
            pending = false;
            failures = pauses = 0;
            retryAt = 0;
        }
        if (desired == observed)
        {
            if (pending)
            {
                Confirmed(now);
            }
            if (double.IsNaN(matchingSince))
            {
                matchingSince = now;
            }
            if (now - matchingSince >= 8)
            {
                repeatedOverrides = 0;
                if (desired)
                {
                    overriddenUntil = double.NegativeInfinity;
                }
                Yielding = false;
            }
            pending = false;
            failures = pauses = 0;
            retryAt = 0;
            return false;
        }
        matchingSince = double.NaN;
        // A confirmed ON can be undone by another controller between two
        // samples. Do not click again immediately. OFF and new devices stay independent.
        if (desired && now >= lastConfirmed && now - lastConfirmed < 1d)
        {
            return false;
        }
        if (desired && (repeatedOverrides >= 2 || now < overriddenUntil))
        {
            if (!Yielding && repeatedOverrides >= 2)
            {
                overriddenUntil = now + 90;
            }
            Yielding = true;
            return false;
        }
        if (repeatedOverrides >= 1 && now >= lastConfirmed && now - lastConfirmed < 12)
        {
            return false;
        }
        if (pending)
        {
            if (now - requestedAt < settings.ConfirmationTimeout)
            {
                return false;
            }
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
    private double lastOn = double.NegativeInfinity;
    private double darkUntil = double.NegativeInfinity;
    private bool previous;

    internal bool Allow(bool active, double now)
    {
        if (now < last)
        {
            Reset();
        }
        // Prefer darkness when two controllers alternate. Same-state retries and
        // new mounts still use their own confirmation and failure clocks.
        if (active && now < darkUntil)
        {
            return false;
        }
        return now - last >= (active != previous ? 1.5 : .5);
    }

    internal void Sent(bool active, double now)
    {
        if (now < last)
        {
            Reset();
        }
        if (active && !previous && now - lastOn <= 8)
        {
            darkUntil = now + 12;
        }
        if (active)
        {
            lastOn = now;
        }
        previous = active;
        last = now;
    }

    internal void Reset()
    {
        previous = false;
        last = lastOn = darkUntil = double.NegativeInfinity;
    }
}
