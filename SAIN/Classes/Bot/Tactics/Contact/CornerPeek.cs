using System;

namespace SAIN.SAINComponent.Classes.Tactics.Contact;

public sealed class CornerPeekConfig
{
    public bool Enabled { get; set; } = true;
    public double Chance { get; set; } = 50;
    public double MinDistance { get; set; } = 5;
    public double MaxDistance { get; set; } = 25;
    public double MaxStep { get; set; } = 1;
    public double ExposedMin { get; set; } = .25;
    public double ExposedMax { get; set; } = .45;
    public double HiddenMin { get; set; } = .18;
    public double HiddenMax { get; set; } = .32;
    public int MaxPeeks { get; set; } = 2;
    public double SequenceLimit { get; set; } = 4;
    public double CooldownMin { get; set; } = 4;
    public double CooldownMax { get; set; } = 6;
    public double SightGrace { get; set; } = 1.2;
    public double JumpShare { get; set; } = 25;
    public double RunShare { get; set; } = 15;

    public void Validate()
    {
        void Range(double x, double a, double b, string n)
        {
            if (!TacticValue.Finite(x) || x < a || x > b)
            {
                throw new ArgumentException("Corner peek: invalid " + n);
            }
        }

        Range(Chance, 0, 100, nameof(Chance));
        Range(MinDistance, 3, 20, nameof(MinDistance));
        Range(MaxDistance, 5, 40, nameof(MaxDistance));
        Range(MaxStep, .5, 1, nameof(MaxStep));
        Range(ExposedMin, .2, 1, nameof(ExposedMin));
        Range(ExposedMax, .2, 1, nameof(ExposedMax));
        Range(HiddenMin, .1, .6, nameof(HiddenMin));
        Range(HiddenMax, .1, .6, nameof(HiddenMax));
        Range(MaxPeeks, 1, 2, nameof(MaxPeeks));
        Range(SequenceLimit, 2, 5, nameof(SequenceLimit));
        Range(CooldownMin, 2, 15, nameof(CooldownMin));
        Range(CooldownMax, 2, 15, nameof(CooldownMax));
        Range(SightGrace, .5, 1.2, nameof(SightGrace));
        Range(JumpShare, 0, 100, nameof(JumpShare));
        Range(RunShare, 0, 100, nameof(RunShare));
        if (
            MinDistance >= MaxDistance
            || ExposedMin > ExposedMax
            || HiddenMin > HiddenMax
            || CooldownMin > CooldownMax
            || JumpShare + RunShare > 100
            || HiddenMax >= SightGrace
        )
        {
            throw new ArgumentException("Corner peek: inconsistent ranges or style shares.");
        }
    }
}

public sealed class CornerPeekFrame
{
    public CombatStepFrame Combat = new();
    public bool GeometryFresh;
    public bool LaneSafe;
    public bool AtGoal;
    public bool Hidden;
    public bool Open;
    public bool Grounded = true;
    public bool RouteValid = true;
    public double Speed;
    public double SinceHit = 10;
}

public sealed class CornerPeekTrace
{
    internal int LastOpenPeek;
    public string State = "planning";
    public string Reason = "corner-selected";
    public string Target = "";
    public string Action = "";
    public string Style = "step";
    public string RequestedStyle = "step";
    public string Source = "personal-vision";
    public int Episode;
    public int Peeks;
    public int Shots;
    public int ExposedShots;
    public int Jumps;
    public double Chance;
    public double Roll;
    public double StyleRoll;
    public double Remaining;
    public double PhaseRemaining;
    public double ValidFor;
    public double ContactAge;
    public double KnownX;
    public double KnownY;
    public double KnownZ;
    public double ExposedX;
    public double ExposedY;
    public double ExposedZ;
    public double HiddenX;
    public double HiddenY;
    public double HiddenZ;
    public double GoalX;
    public double GoalY;
    public double GoalZ;
    public double Travel;
    public bool Selected;
    public bool Requested;
    public bool Arrived;
    public bool HiddenObserved;
    public bool OpenObserved;
    public bool AirborneObserved;
    public bool LandedObserved;
    public bool Grace;
    public string[] Alternatives = Array.Empty<string>();
}

// zzap DiamondStepper: one corner style for the engagement; timed taps continue while contact remains eligible.
public sealed class CornerPeek
{
    public readonly PreparationWait Preparation = new();

    public CornerPeekTrace? Trace { get; private set; }

    public bool Active
    {
        get { return Trace != null && Trace.Selected && Trace.State != "ended"; }
    }

    public bool Moving
    {
        get { return Trace?.State is "retreat" or "peek" or "crossing"; }
    }

    public bool WantsRoute
    {
        get { return Trace?.State is "retreat-pending" or "peek-pending" or "crossing-pending"; }
    }

    public bool Holding
    {
        get { return Trace?.State is "exposed" or "hidden"; }
    }

    public double Deadline { get; private set; }
    public double NextAttempt { get; private set; }
    public ContactPoint Exposed { get; private set; }
    public ContactPoint HiddenPoint { get; private set; }
    public ContactPoint Goal { get; private set; }
    public ContactPoint Known { get; private set; }
    private double _last;
    private double _started;
    private double _lastVisible;
    private double _phaseEnd;
    private double _cooldown;
    private double _progressAt;
    private ContactPoint _previous;
    private ContactPoint _progress;
    private double _exposedDuration;
    private double _hiddenDuration;
    private ContactPoint _selectionOrigin;
    private bool _originSettled;
    private double _nextJump;
    private double _jumpWindow;

    public bool Begin(
        CombatStepFrame f,
        int episode,
        CornerPeekConfig c,
        double roll,
        double styleRoll,
        double durationRoll,
        double cooldownRoll,
        bool bold
    )
    {
        if (
            Active
            || f.Now < NextAttempt
            || !Unit(roll)
            || !Unit(styleRoll)
            || !Unit(durationRoll)
            || !Unit(cooldownRoll)
            || !Finite(f.Now)
        )
        {
            return false;
        }
        _cooldown = 0;
        NextAttempt = f.Now;
        Trace = new()
        {
            Episode = episode,
            Target = f.Target,
            Action = f.Action,
            Chance = c.Chance,
            Roll = roll * 100,
            StyleRoll = styleRoll * 100,
        };
        if (!c.Enabled || roll * 100 >= c.Chance)
        {
            End(!c.Enabled ? "corner-disabled" : "corner-roll-declined", f.Now);
            return false;
        }
        if (Scope(f).Length > 0 || !f.Visible || f.Source != "personal-vision" || !Point(f.Known) || !Point(f.Position) || !Distance(f, c))
        {
            End("corner-no-visible-opportunity", f.Now);
            return false;
        }
        Trace.Selected = true;
        Trace.Style = Trace.RequestedStyle = bold
            ? (
                styleRoll * 100 < c.JumpShare ? "jump"
                : styleRoll * 100 < c.JumpShare + c.RunShare ? "run-by"
                : "step"
            )
            : "step";
        Preparation.Clear();
        Exposed = _previous = _progress = _selectionOrigin = f.Position;
        _originSettled = false;
        Known = f.Known;
        _last = _started = _lastVisible = _progressAt = f.Now;
        Deadline = double.MaxValue;
        _exposedDuration = Mix(c.ExposedMin, c.ExposedMax, durationRoll);
        _hiddenDuration = Mix(c.HiddenMin, c.HiddenMax, 1 - durationRoll);
        Trace.ExposedX = Exposed.X;
        Trace.ExposedY = Exposed.Y;
        Trace.ExposedZ = Exposed.Z;
        Update(f.Now);
        return true;
    }

    // Stop releases the path before physical inertia ends. Capture the firing origin once,
    // before probing geometry, without extending the planning or sequence deadlines.
    public bool SettleOrigin(ContactPoint position, double speed, bool grounded, double now)
    {
        if (!Active || Trace!.State != "planning")
        {
            return false;
        }
        if (!Point(position) || !Finite(speed) || speed < 0 || !Finite(now) || now < _last)
        {
            End("corner-invalid-planning-origin", now);
            return false;
        }
        _originSettled = true;
        Exposed = position;
        Trace.ExposedX = position.X;
        Trace.ExposedY = position.Y;
        Trace.ExposedZ = position.Z;
        Trace.Reason = "corner-planning-origin-settled";
        return true;
    }

    public bool Plan(ContactPoint hidden, string style, double now)
    {
        if (
            !Active
            || Trace!.State != "planning"
            || !Point(hidden)
            || style != "step" && style != "jump" && style != "run-by"
            || !Finite(now)
            || now < _last
            || now >= Deadline
        )
        {
            return false;
        }
        HiddenPoint = hidden;
        Trace.HiddenX = hidden.X;
        Trace.HiddenY = hidden.Y;
        Trace.HiddenZ = hidden.Z;
        Trace.Style = style;
        Trace.State = "exposed";
        Trace.Reason = "corner-plan-validated";
        _phaseEnd = now + .6;
        _last = now;
        Update(now);
        return true;
    }

    public void Alternative(string reason)
    {
        if (Trace != null)
        {
            Trace.Alternatives = TacticValue.KeepLast(Trace.Alternatives, reason, 6);
        }
    }

    public bool Request(double now)
    {
        if (!Active || !WantsRoute || !Finite(now) || now < _last || now >= Deadline)
        {
            return false;
        }
        string phase = Trace!.State;
        Trace.State =
            phase == "peek-pending" ? "peek"
            : phase == "crossing-pending" ? "crossing"
            : "retreat";
        Trace.Reason = "corner-route-requested";
        Trace.Requested = true;
        Trace.Arrived = false;
        if (phase == "peek-pending")
        {
            _jumpWindow = now + .45;
        }
        Trace.GoalX = Goal.X;
        Trace.GoalY = Goal.Y;
        Trace.GoalZ = Goal.Z;
        _progress = _previous;
        _progressAt = _last = now;
        _phaseEnd =
            now
            + (
                Trace.Style == "step" ? (Goal - _previous).Length + .6
                : phase == "crossing-pending" ? (Goal - _previous).Length / 4 + .6
                : phase == "peek-pending" ? _exposedDuration
                : _hiddenDuration
            );
        Update(now);
        return true;
    }

    public bool Observe(CornerPeekFrame f, CornerPeekConfig c, string gate)
    {
        if (!Active)
        {
            return false;
        }
        var b = f.Combat;
        double now = b.Now;
        if (gate.Length == 0)
        {
            gate = Scope(b, Trace!.State == "peek" && Trace.Jumps == 1, Trace.State == "crossing");
        }
        if (gate.Length > 0)
        {
            End(gate, now);
            return false;
        }
        if (
            !c.Enabled
            || !Finite(now)
            || now < _last
            || !Point(b.Position)
            || !Point(b.Known)
            || !Finite(f.Speed)
            || f.Speed < 0
            || !Finite(f.SinceHit)
        )
        {
            End("corner-invalid-or-stale-observation", now);
            return false;
        }
        if (b.Target != Trace!.Target || b.Action != Trace.Action || !f.RouteValid)
        {
            End("corner-owner-or-contact-changed", now);
            return false;
        }
        if (now >= Deadline)
        {
            End("corner-sequence-time-limit", now);
            return false;
        }
        if (!Distance(b, c))
        {
            End("corner-range-or-recent-hit", now);
            return false;
        }
        if (b.Visible)
        {
            _lastVisible = now;
            Known = b.Known;
        }
        else if (!MayKeep(now, c))
        {
            End("corner-personal-contact-expired", now);
            return false;
        }
        double delta = (b.Position - _previous).Length;
        if (Moving)
        {
            Trace.Travel += delta;
        }
        if ((b.Position - _progress).Length >= .06)
        {
            _progress = b.Position;
            _progressAt = now;
        }
        _previous = b.Position;
        _last = now;
        Trace.Grace = !b.Visible;
        if (Trace.State == "planning")
        {
            Update(now);
            return Active;
        }
        if (Trace.State == "peek" && Trace.Jumps > 0 && !f.Grounded)
        {
            Trace.AirborneObserved = true;
        }
        if (Trace.AirborneObserved && f.Grounded)
        {
            Trace.LandedObserved = true;
        }
        if (Moving)
        {
            bool arrived = f.AtGoal;
            if (Trace.Style == "step")
            {
                arrived &= f.GeometryFresh && (Trace.State == "peek" ? f.Open : f.Hidden);
                if (!arrived && now >= _phaseEnd)
                {
                    End("corner-step-timeout", now);
                    return false;
                }
            }
            if (arrived || now >= _phaseEnd)
            {
                Trace.Arrived = f.AtGoal;
                if (Trace.State == "peek")
                {
                    Trace.Peeks++;
                    if (f.Open)
                    {
                        Trace.OpenObserved = true;
                        Trace.LastOpenPeek = Trace.Peeks;
                    }
                    Trace.State = "exposed";
                    Trace.Reason = f.AtGoal ? "corner-exposure-arrived" : "corner-exposure-timer";
                    _phaseEnd = now + _exposedDuration;
                }
                else
                {
                    Trace.HiddenObserved |= f.Hidden;
                    if (Trace.State == "crossing")
                    {
                        End(f.AtGoal ? "corner-crossing-arrived" : "corner-crossing-timer", now);
                        return false;
                    }
                    Trace.State = "hidden";
                    Trace.Reason = f.AtGoal ? "corner-cover-arrived" : "corner-cover-timer";
                    _phaseEnd = now + _hiddenDuration;
                }
            }
        }
        else if (Trace.State == "exposed")
        {
            if (f.Open)
            {
                Trace.OpenObserved = true;
                Trace.LastOpenPeek = Trace.Peeks;
            }
            if (now >= _phaseEnd)
            {
                Trace.State = Trace.Style == "run-by" ? "crossing-pending" : "retreat-pending";
                Goal = HiddenPoint;
                Trace.Reason = "corner-exposure-window-ended";
            }
        }
        else if (Trace.State == "hidden")
        {
            if (now >= _phaseEnd)
            {
                Trace.State = "peek-pending";
                Goal = Exposed;
                Trace.Reason = "corner-next-peek";
            }
        }
        Update(now);
        return Active;
    }

    public bool MayKeep(double now, CornerPeekConfig c)
    {
        return Active && Finite(now) && now >= _last && now - _lastVisible <= c.SightGrace && now < Deadline;
    }

    public bool MayJump(double now, double forwardSpeed, double remaining, bool grounded, bool canJump, double stamina)
    {
        return Active
            && Trace!.Style == "jump"
            && Trace.State == "peek"
            && Trace.Jumps < 3
            && grounded
            && canJump
            && Finite(forwardSpeed)
            && forwardSpeed >= 1.1
            && Finite(now)
            && now >= _nextJump
            && now <= _jumpWindow;
    }

    public void JumpAccepted(bool accepted, double cooldownRoll = .5)
    {
        if (Active && Trace!.State == "peek" && Trace.Jumps < 3)
        {
            if (accepted)
            {
                Trace.Jumps++;
                _nextJump = _last + 2.5 + 1.5 * Math.Max(0, Math.Min(1, cooldownRoll));
                _phaseEnd = _last + .55;
                Trace.Reason = "corner-jump-requested";
            }
            else
            {
                Fallback("jump refused by native mover");
            }
        }
    }

    public void Fallback(string why)
    {
        if (Trace == null)
        {
            return;
        }
        Alternative(Trace.Style + ": " + why + "; using lateral step");
        Trace.Style = "step";
    }

    public void Shot(double now, bool canShoot)
    {
        if (!Active || !Trace!.Requested && !Trace.OpenObserved || !Finite(now) || now < _last || now >= Deadline)
        {
            return;
        }
        Trace.Shots++;
        if (canShoot && Trace.State == "exposed" && Trace.OpenObserved)
        {
            Trace.ExposedShots++;
        }
    }

    public void End(string why, double now)
    {
        if (Trace == null || Trace.State == "ended")
        {
            return;
        }
        Trace.State = "ended";
        Trace.Reason = why;
        Trace.ValidFor = Trace.Remaining = Trace.PhaseRemaining = 0;
        Trace.Grace = false;
        if (Finite(now))
        {
            NextAttempt = Math.Max(NextAttempt, now + _cooldown);
        }
    }

    private void Update(double now)
    {
        if (!Active)
        {
            return;
        }
        var t = Trace!;
        t.Remaining = 0;
        t.PhaseRemaining = Holding ? Math.Max(0, _phaseEnd - now) : 0;
        t.ValidFor = .2;
        t.ContactAge = Math.Max(0, now - _lastVisible);
        t.KnownX = Known.X;
        t.KnownY = Known.Y;
        t.KnownZ = Known.Z;
    }

    public static bool Lane(ContactPoint start, ContactPoint end, ContactPoint p, bool airborne = false)
    {
        if (!Point(start) || !Point(end) || !Point(p))
        {
            return false;
        }
        var d = end - start;
        double len = d.X * d.X + d.Z * d.Z;
        if (len < .01)
        {
            return (p - start).Length <= .2;
        }
        double u = ((p.X - start.X) * d.X + (p.Z - start.Z) * d.Z) / len;
        double x = start.X + u * d.X;
        double z = start.Z + u * d.Z;
        return u >= -.15
            && u <= 1.15
            && Math.Sqrt((p.X - x) * (p.X - x) + (p.Z - z) * (p.Z - z)) <= .25
            && p.Y >= Math.Min(start.Y, end.Y) - .3
            && p.Y <= Math.Max(start.Y, end.Y) + (airborne ? 1.2 : .3);
    }

    public static string Scope(CombatStepFrame f, bool ownedAir = false, bool ownedSprint = false)
    {
        if (!f.Enabled || !f.Pmc || !f.Authority || !f.Active || f.Ghost)
        {
            return "corner-out-of-scope";
        }
        if (f.Action != "StandAndShoot" && f.Action != "DogFight" || !f.NativeRouteValid)
        {
            return "corner-native-owner-changed";
        }
        if (f.Busy || f.Immobile)
        {
            return "corner-native-priority";
        }
        return "";
    }

    private static bool Distance(CombatStepFrame f, CornerPeekConfig c)
    {
        return Finite(f.Distance) && f.Distance >= c.MinDistance && f.Distance <= c.MaxDistance;
    }

    private static bool Unit(double x)
    {
        return Finite(x) && x >= 0 && x < 1;
    }

    private static bool Point(ContactPoint x)
    {
        return Finite(x.X) && Finite(x.Y) && Finite(x.Z);
    }

    private static bool Finite(double x)
    {
        return TacticValue.Finite(x);
    }

    private static double Mix(double a, double b, double x)
    {
        return a + (b - a) * x;
    }
}
