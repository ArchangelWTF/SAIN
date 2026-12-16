using System;
using System.Collections.Generic;

namespace SAIN.SAINComponent.Classes.Tactics.Contact;

public sealed class CombatStepConfig
{
    public bool Enabled { get; set; } = true;
    public double MinDistance { get; set; } = 3;
    public double MaxDistance { get; set; } = 25;
    public double Radius { get; set; } = 1.5;
    public double StepMin { get; set; } = .35;
    public double StepMax { get; set; } = .7;

    public Dictionary<string, double> Chances { get; set; } =
        new()
        {
            ["Normal"] = 100,
            ["Chad"] = 100,
            ["GigaChad"] = 100,
            ["Wreckless"] = 100,
            ["Rat"] = 0,
            ["SnappingTurtle"] = 0,
            ["Coward"] = 0,
            ["Timmy"] = 0,
        };
}

public sealed class CombatStepFrame
{
    public bool Enabled = true;
    public bool Pmc = true;
    public bool Authority = true;
    public bool Active = true;
    public bool Ghost;
    public bool Visible = true;
    public bool NativeRouteValid = true;
    public bool Urgent;
    public bool Busy;
    public bool Immobile;
    public string Target = "";
    public string Action = "StandAndShoot";
    public string Personality = "Normal";
    public string Source = "personal-vision";
    public double Now;
    public double Distance;
    public double ContactAge;
    public ContactPoint Position;
    public ContactPoint Known;
}

public sealed class CombatStepTrace
{
    public string State = "planning";
    public string Target = "";
    public double ActualDistance;
    public int Requests;
    public int Episode;
    public int CompletedSteps;
    public bool Requested;
    public bool MovementObserved;
}

// Pure, bounded policy. An accepted movement request never counts as observed movement.
public sealed class CombatStep
{
    public CombatStepTrace? Trace { get; private set; }

    public bool Active
    {
        get { return Trace?.State is "planning" or "moving"; }
    }

    public double NextAttempt { get; private set; }
    public double Deadline { get; private set; }
    public double StepDeadline { get; private set; }
    public ContactPoint Anchor { get; private set; }

    private ContactPoint _previous;
    private ContactPoint _progress;
    private double _last;
    private double _cooldown;
    private int _episode;
    private double _stepTravel;
    private bool _stepCounted;

    public static string Gate(CombatStepFrame f, CombatStepConfig c)
    {
        if (!c.Enabled || !f.Enabled || !f.Pmc || !f.Authority || !f.Active || f.Ghost)
        {
            return "movement-out-of-scope";
        }

        if (!f.NativeRouteValid)
        {
            return "movement-route-replaced";
        }

        if (f.Action != "StandAndShoot" && f.Action != "DogFight")
        {
            return "movement-native-action-changed";
        }

        if ((!f.Visible && f.ContactAge >= 1) || string.IsNullOrEmpty(f.Target))
        {
            return "movement-no-visible-contact";
        }

        if (
            !Finite(f.Position)
            || !Finite(f.Known)
            || !TacticValue.Finite(f.Now)
            || f.Now < 0
            || !TacticValue.Finite(f.ContactAge)
            || f.ContactAge < 0
            || !TacticValue.Finite(f.Distance)
            || f.Distance < c.MinDistance
            || f.Distance > c.MaxDistance
        )
        {
            return "movement-contact-out-of-range";
        }

        if (f.Busy)
        {
            return "movement-native-priority";
        }

        if (f.Immobile)
        {
            return "movement-mobility-unavailable";
        }

        return "";
    }

    public bool Begin(CombatStepFrame f, CombatStepConfig c, double roll, double durationRoll, double cooldownRoll)
    {
        if (Active || !TacticValue.Finite(f.Now) || f.Now < NextAttempt || !Unit(roll) || !Unit(durationRoll) || !Unit(cooldownRoll))
        {
            return false;
        }

        _cooldown = 0;
        NextAttempt = f.Now;
        string gate = Gate(f, c);
        double chance = c.Chances.TryGetValue(f.Personality, out var value) ? value : 0;
        Trace = new() { Episode = ++_episode, Target = f.Target };
        if (gate.Length > 0)
        {
            End(f.Now);
            return false;
        }

        if (roll * 100 >= chance)
        {
            End(f.Now);
            return false;
        }

        Anchor = _previous = _progress = f.Position;
        _last = f.Now;
        // DiamondStepper runs for the engagement, not short COMET sequences.
        Deadline = double.MaxValue;
        StepDeadline = f.Now;
        return true;
    }

    public bool Observe(CombatStepFrame f, CombatStepConfig c, bool firingPause = false)
    {
        if (!Active)
        {
            return false;
        }

        string gate = Gate(f, c);
        if (gate.Length > 0)
        {
            End(f.Now);
            return false;
        }

        if (f.Target != Trace!.Target)
        {
            End(f.Now);
            return false;
        }

        if (f.Now < _last)
        {
            End(f.Now);
            return false;
        }

        double delta = (f.Position - _previous).Length;
        if (Trace.Requested)
        {
            Trace.ActualDistance += delta;
        }

        if (Trace.Requested && !firingPause)
        {
            _stepTravel += delta;
        }

        if (Trace.Requested && !_stepCounted && !firingPause && f.Now >= StepDeadline)
        {
            Trace.CompletedSteps++;
            _stepCounted = true;
        }

        Trace.MovementObserved |= Trace.Requested && Trace.ActualDistance >= .1;
        _previous = f.Position;
        _last = f.Now;
        if ((f.Position - _progress).Length >= .08)
        {
            _progress = f.Position;
        }

        if (f.Now >= Deadline)
        {
            End(f.Now);
            return false;
        }

        return true;
    }

    public bool Request(ContactPoint goal, double now, double durationRoll, CombatStepConfig c)
    {
        if (
            !Active
            || !Unit(durationRoll)
            || !TacticValue.Finite(now)
            || now < _last
            || now >= Deadline
            || now < StepDeadline
            || !Finite(goal)
        )
        {
            return false;
        }

        Trace!.State = "moving";
        _stepTravel = 0;
        _stepCounted = false;
        Trace.Requested = true;
        Trace.Requests++;
        StepDeadline = Math.Min(Deadline, now + Mix(c.StepMin, c.StepMax, durationRoll));
        return true;
    }

    public void End(double now)
    {
        if (Trace == null)
        {
            return;
        }

        Trace.State = "ended";
        if (TacticValue.Finite(now))
        {
            NextAttempt = Math.Max(NextAttempt, now + _cooldown);
        }
    }

    public void ResumeAfterPause(double now)
    {
        if (!Active || !TacticValue.Finite(now))
        {
            return;
        }

        _progress = _previous;
        StepDeadline = now;
        _stepTravel = 0;
        _stepCounted = true;
    }

    internal static ContactPoint Candidate(
        ContactPoint position,
        ContactPoint anchor,
        ContactPoint known,
        int index,
        int sign,
        double radius,
        out string direction
    )
    {
        var forward = new ContactPoint(known.X - position.X, 0, known.Z - position.Z);
        if (forward.Length < .1)
        {
            direction = "";
            return position;
        }

        forward *= 1 / forward.Length;
        var side = new ContactPoint(forward.Z, 0, -forward.X) * (index % 2 == 0 ? sign : -sign);
        var axis =
            index < 2 ? side
            : index < 4 ? side - forward
            : side + forward;
        direction =
            index < 2 ? ((index == 0 ? sign : -sign) < 0 ? "left" : "right")
            : index < 4 ? "diagonal-back"
            : "diagonal-forward";
        if (index == 0 && (anchor - position).Length > radius * .65)
        {
            axis = anchor - position;
            direction = "toward-anchor";
        }

        return position + axis * (Math.Min(.85, radius * .75) / axis.Length);
    }

    public static bool Route(ContactPoint anchor, ContactPoint start, ContactPoint end, ContactPoint[] route, bool complete, double radius)
    {
        if (!complete || route == null || route.Length < 2 || !Finite(start) || !Finite(end))
        {
            return false;
        }

        foreach (var point in route)
        {
            if (!Finite(point))
            {
                return false;
            }
        }

        return true;
    }

    private static bool Finite(ContactPoint p)
    {
        return TacticValue.Finite(p.X) && TacticValue.Finite(p.Y) && TacticValue.Finite(p.Z);
    }

    private static bool Unit(double v)
    {
        return TacticValue.Finite(v) && v >= 0 && v < 1;
    }

    private static double Mix(double a, double b, double t)
    {
        return a + (b - a) * t;
    }
}
