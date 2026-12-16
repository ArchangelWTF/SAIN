using System;
using SAIN.Preset.Shared.GlobalSettings.Categories;

namespace SAIN.SAINComponent.Classes.WeaponFunction;

internal sealed class DeviceCommandClock
{
    private bool _target;
    private bool _initialized;
    private bool _pending;
    private double _requestedAt;
    private double _retryAt;
    private double _nextCommand;
    private int _failures;
    private int _pauses;

    private double _lastConfirmed = double.NegativeInfinity;
    private int _repeatedOverrides;
    private double _matchingSince = double.NaN;
    private double _overriddenUntil = double.NegativeInfinity;

    internal bool Yielding { get; private set; }

    internal void Confirmed(double now)
    {
        _pending = false;
        // Another controller can immediately undo a successful command.
        // Yield on repeated conflicts, even if every request was accepted.
        // A successful probe after the pause does not prove that the other
        // controller relinquished the device. Wait for a sustained match.
        _repeatedOverrides =
            _target && _repeatedOverrides >= 1 ? 2
            : now >= _lastConfirmed && now - _lastConfirmed <= 8 ? _repeatedOverrides + 1
            : 0;
        _matchingSince = now;
        _lastConfirmed = now;
    }

    internal void Suspend()
    {
        _pending = false;
        _matchingSince = double.NaN;
    }

    internal bool ShouldSend(bool desired, bool observed, double now, TacticalDeviceSettings settings)
    {
        // A short ambush can request OFF while another owner has already
        // switched this device off. Keep the conflict across that handoff.
        if (now < _lastConfirmed)
        {
            _overriddenUntil = double.NegativeInfinity;
        }

        if (!_initialized || _target != desired || now < _lastConfirmed)
        {
            _initialized = true;
            _target = desired;
            Yielding = false;
            _matchingSince = double.NaN;
            _lastConfirmed = double.NegativeInfinity;
            _repeatedOverrides = 0;
            _pending = false;
            _failures = _pauses = 0;
            _retryAt = 0;
        }

        if (desired == observed)
        {
            if (_pending)
            {
                Confirmed(now);
            }

            if (double.IsNaN(_matchingSince))
            {
                _matchingSince = now;
            }

            if (now - _matchingSince >= 8)
            {
                _repeatedOverrides = 0;
                if (desired)
                {
                    _overriddenUntil = double.NegativeInfinity;
                }

                Yielding = false;
            }

            _pending = false;
            _failures = _pauses = 0;
            _retryAt = 0;
            return false;
        }

        _matchingSince = double.NaN;
        // A confirmed ON can be undone by another controller between two
        // samples. Do not click again immediately. OFF and new devices stay independent.
        if (desired && now >= _lastConfirmed && now - _lastConfirmed < 1d)
        {
            return false;
        }

        if (desired && (_repeatedOverrides >= 2 || now < _overriddenUntil))
        {
            if (!Yielding && _repeatedOverrides >= 2)
            {
                _overriddenUntil = now + 90;
            }

            Yielding = true;
            return false;
        }

        if (_repeatedOverrides >= 1 && now >= _lastConfirmed && now - _lastConfirmed < 12)
        {
            return false;
        }

        if (_pending)
        {
            if (now - _requestedAt < settings.ConfirmationTimeout)
            {
                return false;
            }

            _pending = false;
            if (++_failures >= settings.AttemptsBeforePause)
            {
                _retryAt = now + Math.Min(settings.MaximumPause, settings.InitialPause * Math.Pow(2, Math.Min(_pauses++, 10)));
                _failures = 0;
            }
        }

        return now >= _nextCommand && now >= _retryAt;
    }

    internal void Sent(double now, TacticalDeviceSettings settings)
    {
        _pending = true;
        _requestedAt = now;
        _nextCommand = now + settings.CommandInterval;
    }
}

// Keep the spacing across ambush, rest and ordinary light control handoffs.
internal sealed class DeviceTransition
{
    private double _last = double.NegativeInfinity;
    private double _lastOn = double.NegativeInfinity;
    private double _darkUntil = double.NegativeInfinity;
    private bool _previous;

    internal bool Allow(bool active, double now)
    {
        if (now < _last)
        {
            Reset();
        }

        // Prefer darkness when two controllers alternate. Same-state retries and
        // new mounts still use their own confirmation and failure clocks.
        if (active && now < _darkUntil)
        {
            return false;
        }

        return now - _last >= (active != _previous ? 1.5 : .5);
    }

    internal void Sent(bool active, double now)
    {
        if (now < _last)
        {
            Reset();
        }

        if (active && !_previous && now - _lastOn <= 8)
        {
            _darkUntil = now + 12;
        }

        if (active)
        {
            _lastOn = now;
        }

        _previous = active;
        _last = now;
    }

    internal void Reset()
    {
        _previous = false;
        _last = _lastOn = _darkUntil = double.NegativeInfinity;
    }
}
