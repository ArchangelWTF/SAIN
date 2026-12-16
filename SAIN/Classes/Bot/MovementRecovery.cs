using System;

namespace SAIN.SAINComponent.Classes;

internal sealed class MovementRecoveryConfig
{
    public bool Enabled { get; set; } = true;
    public bool Teleport { get; set; } = false;
    public double SampleInterval { get; set; } = .5;
    public double ProgressDistance { get; set; } = .6;
    public double EarlyJumpAfter { get; set; } = 1;
    public double RepathAfter { get; set; } = 3;
    public double JumpAfter { get; set; } = 5;
    public double TeleportAfter { get; set; } = 8;
    public double StopAfter { get; set; } = 14;
    public double TeleportDistance { get; set; } = 2;
    public double HumanDistance { get; set; } = 50;
}

internal sealed class MovementRecoveryFrame
{
    public double Now;
    public double X;
    public double Y;
    public double Z;
    public bool Scoped = true;
    public bool Intent;
    public bool MissingCoverRoute;
    public string Pause = "";
    public string Owner = "";
    public string Action = "";
    public string Route = "";
    public string Contact = "";
}

internal sealed class MovementRecoveryTrace
{
    public string BlockingDoor { get; set; } = "";
    public string BlockingDoorState { get; set; } = "";
    public double StationaryPauseSeconds { get; set; }
    public string SelfAction { get; set; } = "";
    public bool Healing { get; set; }
    public bool Reloading { get; set; }
    public bool ReloadOperation { get; set; }
    public bool HandsBusy { get; set; }
    public string State { get; set; } = "idle";
    public string Reason { get; set; } = "recovery-no-movement-intent";
    public string Step { get; set; } = "";
    public string Result { get; set; } = "";
    public string Owner { get; set; } = "";
    public string Action { get; set; } = "";
    public string Route { get; set; } = "";
    public string Contact { get; set; } = "";
    public int Incident { get; set; }
    public double StalledSeconds { get; set; }
    public double Displacement { get; set; }
    public double ValidFor { get; set; }
    public bool TeleportEnabled { get; set; }
    public bool MissingCoverRoute { get; set; }
}

// No Unity references and no path identity based reset. Only physical progress clears an incident.
internal sealed class MovementRecoveryPolicy
{
    private double _last = double.NaN;
    private double _anchorX;
    private double _anchorY;
    private double _anchorZ;
    private double _stall;
    private bool _anchored;
    private bool _eligible;
    private bool _exhausted;
    private bool _teleported;
    private int _steps;
    private int _incident;
    public MovementRecoveryTrace Trace { get; private set; } = new();

    public bool Handling
    {
        get { return _anchored && !_exhausted && _eligible && _stall >= 1; }
    }

    public string Observe(MovementRecoveryFrame f, MovementRecoveryConfig c)
    {
        if (!c.Enabled || !f.Scoped || !Finite(f.Now) || !Finite(f.X) || !Finite(f.Y) || !Finite(f.Z))
        {
            End("recovery-out-of-scope");
            return "";
        }
        if (Finite(_last) && f.Now < _last)
        {
            End("recovery-clock-reset");
        }
        double dt = Finite(_last) && f.Now - _last <= Math.Max(1.5, c.SampleInterval * 3) ? f.Now - _last : 0;
        _last = f.Now;
        double moved = _anchored ? Math.Sqrt((f.X - _anchorX) * (f.X - _anchorX) + (f.Z - _anchorZ) * (f.Z - _anchorZ)) : 0;
        Trace.Owner = f.Owner;
        Trace.Action = f.Action;
        Trace.Route = f.Route;
        Trace.Contact = f.Contact;
        Trace.TeleportEnabled = c.Teleport;
        Trace.MissingCoverRoute = f.MissingCoverRoute;
        Trace.Displacement = moved;
        Trace.ValidFor = 0;
        if (_anchored && moved >= c.ProgressDistance && !_teleported)
        {
            bool recovered = _stall >= c.EarlyJumpAfter;
            Anchor(f);
            Trace.State = recovered ? "recovered" : "tracking";
            Trace.Reason = recovered ? "recovery-movement-observed" : "recovery-moving";
            Trace.StalledSeconds = 0;
            Trace.ValidFor = recovered ? 0 : c.SampleInterval * 2;
            return "";
        }
        if (_teleported)
        {
            _anchorX = f.X;
            _anchorY = f.Y;
            _anchorZ = f.Z;
            _teleported = false;
            dt = 0;
        } // A correction is not proof of recovery.
        if (!f.Intent || f.Pause.Length > 0)
        {
            _eligible = false;
            Trace.State = _exhausted ? "exhausted" : "paused";
            Trace.Reason = f.Pause.Length > 0 ? f.Pause : "recovery-no-movement-intent";
            return "";
        }
        if (!_anchored)
        {
            Anchor(f);
        }
        if (_eligible)
        {
            _stall += dt;
        }
        _eligible = true;
        Trace.StalledSeconds = _stall;
        Trace.Incident = _incident;
        if (_exhausted)
        {
            Trace.State = "exhausted";
            Trace.Reason = "recovery-awaiting-real-progress";
            return "";
        }
        Trace.ValidFor = c.SampleInterval * 2;
        Trace.State = "tracking";
        Trace.Reason = "recovery-observing-movement";
        for (int i = 0; i < 5; i++)
        {
            if (_stall >= Threshold(c, i) && (_steps & (1 << i)) == 0)
            {
                _steps |= 1 << i;
                Trace.Step = _commands[i];
                Trace.Result = "";
                if (f.MissingCoverRoute && i is 0 or 2 or 3)
                {
                    Trace.State = "skipped";
                    Trace.Reason = "recovery-cover-needs-route";
                    return "";
                }
                if (i == 3 && !c.Teleport)
                {
                    Trace.State = "skipped";
                    Trace.Reason = "recovery-teleport-disabled";
                    return "";
                }
                Trace.State = "requested";
                Trace.Reason = "recovery-stall-stage";
                if (i == 4)
                {
                    _exhausted = true;
                    Trace.ValidFor = 0;
                }
                return _commands[i];
            }
        }
        return "";
    }

    private static readonly string[] _commands = { "early-vault", "repath", "vault-or-jump", "teleport", "stop" };

    private static double Threshold(MovementRecoveryConfig c, int i)
    {
        return i == 0 ? c.EarlyJumpAfter
            : i == 1 ? c.RepathAfter
            : i == 2 ? c.JumpAfter
            : i == 3 ? c.TeleportAfter
            : c.StopAfter;
    }

    private void Anchor(MovementRecoveryFrame f)
    {
        _anchorX = f.X;
        _anchorY = f.Y;
        _anchorZ = f.Z;
        _anchored = true;
        _eligible = false;
        _exhausted = false;
        _teleported = false;
        _stall = 0;
        _steps = 0;
        _incident++;
        Trace.Step = "";
        Trace.Result = "";
        Trace.BlockingDoor = Trace.BlockingDoorState = "";
    }

    public void Result(bool accepted, string reason)
    {
        Trace.State =
            _exhausted ? "exhausted"
            : accepted ? "attempted"
            : "rejected";
        Trace.Reason = reason;
        Trace.Result = accepted ? "accepted-awaiting-movement" : "refused";
        _teleported = accepted && Trace.Step == "teleport";
    }

    public void Exhaust()
    {
        _exhausted = true;
        Trace.ValidFor = 0;
    }

    public void End(string reason)
    {
        _last = double.NaN;
        _anchored = _eligible = _exhausted = _teleported = false;
        _stall = 0;
        _steps = 0;
        Trace = new()
        {
            State = "ended",
            Reason = reason,
            Incident = _incident,
        };
    }

    private static bool Finite(double n)
    {
        return !double.IsNaN(n) && !double.IsInfinity(n);
    }
}
