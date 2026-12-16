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
}

internal sealed class MovementRecoveryTrace
{
    public string State { get; set; } = "idle";
    public string Step { get; set; } = "";
}

// No Unity references and no path identity based reset. Only physical progress clears an incident.
internal sealed class MovementRecoveryPolicy
{
    private double _last = double.NaN;
    private double _anchorX;
    private double _anchorZ;
    private double _stall;
    private bool _anchored;
    private bool _eligible;
    private bool _exhausted;
    private bool _teleported;
    private int _steps;
    private int _incident;

    public MovementRecoveryTrace Trace { get; private set; } = new();

    public string Observe(MovementRecoveryFrame f, MovementRecoveryConfig c)
    {
        if (!c.Enabled || !f.Scoped || !Finite(f.Now) || !Finite(f.X) || !Finite(f.Y) || !Finite(f.Z))
        {
            End();
            return "";
        }

        if (Finite(_last) && f.Now < _last)
        {
            End();
        }

        double dt = Finite(_last) && f.Now - _last <= Math.Max(1.5, c.SampleInterval * 3) ? f.Now - _last : 0;
        _last = f.Now;
        double moved = _anchored ? Math.Sqrt((f.X - _anchorX) * (f.X - _anchorX) + (f.Z - _anchorZ) * (f.Z - _anchorZ)) : 0;
        if (_anchored && moved >= c.ProgressDistance && !_teleported)
        {
            bool recovered = _stall >= c.EarlyJumpAfter;
            Anchor(f);
            Trace.State = recovered ? "recovered" : "tracking";
            return "";
        }

        if (_teleported)
        {
            _anchorX = f.X;
            _anchorZ = f.Z;
            _teleported = false;
            dt = 0;
        } // A correction is not proof of recovery.
        if (!f.Intent || f.Pause.Length > 0)
        {
            _eligible = false;
            Trace.State = _exhausted ? "exhausted" : "paused";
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
        if (_exhausted)
        {
            Trace.State = "exhausted";
            return "";
        }

        Trace.State = "tracking";
        for (int i = 0; i < 5; i++)
        {
            if (_stall >= Threshold(c, i) && (_steps & (1 << i)) == 0)
            {
                _steps |= 1 << i;
                Trace.Step = _commands[i];
                if (f.MissingCoverRoute && i is 0 or 2 or 3)
                {
                    Trace.State = "skipped";
                    return "";
                }

                if (i == 3 && !c.Teleport)
                {
                    Trace.State = "skipped";
                    return "";
                }

                Trace.State = "requested";
                if (i == 4)
                {
                    _exhausted = true;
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
        _anchorZ = f.Z;
        _anchored = true;
        _eligible = false;
        _exhausted = false;
        _teleported = false;
        _stall = 0;
        _steps = 0;
        _incident++;
        Trace.Step = "";
    }

    public void Result(bool accepted)
    {
        Trace.State =
            _exhausted ? "exhausted"
            : accepted ? "attempted"
            : "rejected";
        _teleported = accepted && Trace.Step == "teleport";
    }

    public void End()
    {
        _last = double.NaN;
        _anchored = _eligible = _exhausted = _teleported = false;
        _stall = 0;
        _steps = 0;
        Trace = new() { State = "ended" };
    }

    private static bool Finite(double n)
    {
        return !double.IsNaN(n) && !double.IsInfinity(n);
    }
}
