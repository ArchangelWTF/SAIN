using System;

namespace SAIN.SAINComponent.Classes.Tactics.Contact;

public sealed class FirePauseConfig
{
    public bool Enabled { get; set; } = true;
    public double Chance { get; set; } = 45;
    public double MinDistance { get; set; } = 8;
    public int StepsBeforePause { get; set; } = 2;
    public double AutomaticMin { get; set; } = .2;
    public double AutomaticMax { get; set; } = .3;
    public double SingleMin { get; set; } = .3;
    public double SingleMax { get; set; } = .45;
    public double BrakeLimit { get; set; } = .2;
    public double HitDelay { get; set; } = 1;

    public void Validate()
    {
        void Range(double v, double min, double max, string name)
        {
            if (!TacticValue.Finite(v) || v < min || v > max)
            {
                throw new ArgumentException("Firing pause: invalid " + name);
            }
        }

        Range(Chance, 0, 100, nameof(Chance));
        Range(MinDistance, 3, 40, nameof(MinDistance));
        Range(StepsBeforePause, 2, 6, nameof(StepsBeforePause));
        Range(AutomaticMin, .1, .5, nameof(AutomaticMin));
        Range(AutomaticMax, .1, .5, nameof(AutomaticMax));
        Range(SingleMin, .1, .6, nameof(SingleMin));
        Range(SingleMax, .1, .6, nameof(SingleMax));
        Range(BrakeLimit, .1, .3, nameof(BrakeLimit));
        Range(HitDelay, .5, 5, nameof(HitDelay));
        if (AutomaticMin > AutomaticMax || SingleMin > SingleMax)
        {
            throw new ArgumentException("Firing pause: reversed duration range.");
        }
    }
}

public sealed class FirePauseFrame
{
    public double Now;
    public double SequenceDeadline;
    public double Distance;
    public double SinceHit;
    public double Speed;
    public double ContactAge;
    public int CompletedSteps;
    public string Target = "";
    public string Action = "StandAndShoot";
    public string Weapon = "";
    public string Mode = "automatic";
    public string Gate = "";
    public ContactPoint Known;
    public bool Shooting;
    public bool CanFire;
    public bool RouteFree;
}

public sealed class FirePauseTrace
{
    public string State = "waiting";
    public string Reason = "pause-selected";
    public string Target = "";
    public string Action = "";
    public string Weapon = "";
    public string Mode = "";
    public string Source = "personal-vision";
    public int Episode;
    public int CompletedSteps;
    public int Shots;
    public int StationaryShots;
    public double Chance;
    public double Roll;
    public double Duration;
    public double Remaining;
    public double SequenceRemaining;
    public double BrakeElapsed;
    public double Speed;
    public double ContactAge;
    public double KnownX;
    public double KnownY;
    public double KnownZ;
    public double ValidFor;
    public bool Selected;
    public bool StopRequested;
    public bool StopObserved;
    public string[] Alternatives = Array.Empty<string>();
}

// One attempt inside an existing M01 sequence. Never owns shooting or extends the parent deadline.
public sealed class FirePause
{
    public FirePauseTrace? Trace { get; private set; }

    public bool Pausing
    {
        get { return Trace?.State is "braking" or "settled"; }
    }

    public bool Waiting
    {
        get { return Trace?.State is "waiting" or "resumed"; }
    }

    private double _durationRoll;
    private double _requestedAt;
    private double _settledAt;
    private double _last;
    private double _deadline;
    private double _sequenceDeadline;
    internal const double StationarySpeed = .12;
    private const double StableTime = .05;
    private const double MaxGap = .1;
    private int _tapsAtLastPlant;

    public void Begin(int episode, string target, double now, double roll, double durationSample, FirePauseConfig c)
    {
        if (!TacticValue.Finite(now) || !Unit(roll) || !Unit(durationSample))
        {
            throw new ArgumentException("Firing pause: invalid sample.");
        }
        _durationRoll = durationSample;
        _last = now;
        _tapsAtLastPlant = 0;
        bool selected = c.Enabled && roll * 100 < c.Chance;
        Trace = new()
        {
            Episode = episode,
            Target = target,
            Chance = c.Chance,
            Roll = roll * 100,
            Selected = selected,
            State = selected ? "waiting" : "ended",
            Reason =
                !c.Enabled ? "pause-disabled"
                : selected ? "pause-selected"
                : "pause-roll-declined",
        };
    }

    public bool TryStart(FirePauseFrame f, FirePauseConfig c)
    {
        if (!Waiting)
        {
            return false;
        }
        string why = Gate(f, c);
        if (why != "pause-invalid-observation")
        {
            Update(f);
        }
        if (why.Length == 0 && !f.Shooting)
        {
            why = "pause-waiting-for-fire";
        }
        if (why.Length == 0 && f.CompletedSteps - _tapsAtLastPlant < c.StepsBeforePause)
        {
            why = "pause-waiting-for-two-steps";
        }
        if (why.Length > 0)
        {
            Trace!.Reason = why;
            return false;
        }
        double min = f.Mode == "single" ? c.SingleMin : c.AutomaticMin;
        double max = f.Mode == "single" ? c.SingleMax : c.AutomaticMax;
        double duration = min + (max - min) * _durationRoll;
        Trace!.State = "settled";
        Trace.Reason = "pause-stop-planned";
        Trace.Duration = Trace.Remaining = duration;
        Trace.Weapon = f.Weapon;
        Trace.Mode = f.Mode;
        _requestedAt = _settledAt = _last = f.Now;
        _sequenceDeadline = f.SequenceDeadline;
        _tapsAtLastPlant = f.CompletedSteps;
        _deadline = f.Now + duration;
        Trace.ValidFor = duration;
        return true;
    }

    public void ConfirmRequest()
    {
        if (Pausing)
        {
            Trace!.StopRequested = true;
            Trace.Reason = "pause-stop-requested";
        }
    }

    public bool Observe(FirePauseFrame f, FirePauseConfig c)
    {
        if (!Pausing)
        {
            return false;
        }
        string why = Gate(f, c);
        if (why.Length == 0 && !f.RouteFree)
        {
            why = "pause-route-replaced";
        }
        if (why.Length == 0 && (f.Weapon != Trace!.Weapon || f.Mode != Trace.Mode))
        {
            why = "pause-weapon-changed";
        }
        if (why.Length > 0)
        {
            End(why);
            return false;
        }
        _last = f.Now;
        Update(f);
        Trace!.StopObserved |= f.Speed <= StationarySpeed;
        if (Trace.State == "settled")
        {
            Trace.Remaining = Math.Max(0, _deadline - f.Now);
        }
        if (f.Now >= _deadline)
        {
            End(Trace.Shots > 0 ? "pause-completed" : "pause-completed-without-shot", true);
            return false;
        }
        Trace.ValidFor = Math.Min(MaxGap, Math.Min(_deadline, _sequenceDeadline) - f.Now);
        return true;
    }

    public void Shot(double now)
    {
        if (!Pausing || !Trace!.StopRequested || now < _last || now - _last > MaxGap || now >= _deadline || now >= _sequenceDeadline)
        {
            return;
        }
        Trace.Shots++;
        if (Trace.State == "settled" && Trace.Speed <= StationarySpeed)
        {
            Trace.StationaryShots++;
        }
    }

    private string Gate(FirePauseFrame f, FirePauseConfig c)
    {
        if (!c.Enabled)
        {
            return "pause-disabled";
        }
        if (f.Gate.Length > 0)
        {
            return f.Gate;
        }
        if (
            !TacticValue.Finite(f.Now)
            || !TacticValue.Finite(f.SequenceDeadline)
            || !TacticValue.Finite(f.Distance)
            || !TacticValue.Finite(f.SinceHit)
            || !TacticValue.Finite(f.Speed)
            || f.Speed < 0
            || !TacticValue.Finite(f.ContactAge)
            || f.ContactAge < 0
            || !TacticValue.Finite(f.Known.X)
            || !TacticValue.Finite(f.Known.Y)
            || !TacticValue.Finite(f.Known.Z)
        )
        {
            return "pause-invalid-observation";
        }
        if (f.Target != Trace!.Target)
        {
            return "pause-contact-replaced";
        }
        if (f.Action != "StandAndShoot" && f.Action != "DogFight")
        {
            return "pause-native-action-changed";
        }
        if (f.Distance < c.MinDistance)
        {
            return "pause-too-close";
        }
        if (f.SinceHit < c.HitDelay)
        {
            return "pause-recent-hit";
        }
        if (!f.CanFire || f.Weapon.Length == 0 || f.Mode != "automatic" && f.Mode != "single")
        {
            return "pause-weapon-not-ready";
        }
        return "";
    }

    private void Update(FirePauseFrame f)
    {
        var t = Trace!;
        t.Action = f.Action;
        t.CompletedSteps = f.CompletedSteps;
        t.SequenceRemaining = Math.Max(0, f.SequenceDeadline - f.Now);
        t.Speed = f.Speed;
        t.ContactAge = f.ContactAge;
        t.KnownX = f.Known.X;
        t.KnownY = f.Known.Y;
        t.KnownZ = f.Known.Z;
    }

    public void End(string why, bool completed = false)
    {
        if (Trace == null || Trace.State is "ended" or "resumed")
        {
            return;
        }
        Trace.State = completed ? "resumed" : "ended";
        Trace.Reason = why;
        Trace.ValidFor = Trace.Remaining = 0;
        Trace.Alternatives = new[] { "Keep moving: " + why, "Shooting stays under SAIN control" };
    }

    private static bool Unit(double x)
    {
        return TacticValue.Finite(x) && x >= 0 && x < 1;
    }
}
