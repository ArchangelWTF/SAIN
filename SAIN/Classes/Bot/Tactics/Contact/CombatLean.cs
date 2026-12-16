using System;

namespace SAIN.SAINComponent.Classes.Tactics.Contact;

public sealed class CombatLeanConfig
{
    public bool Enabled { get; set; } = true;
    public double Chance { get; set; } = 60;
    public double MinDistance { get; set; } = 3;
    public double MaxDistance { get; set; } = 25;
    public double HoldMin { get; set; } = .35;
    public double HoldMax { get; set; } = 1;
    public double BurstIntervalMin { get; set; } = .25;
    public double BurstIntervalMax { get; set; } = .4;
    public int BurstChangesMin { get; set; } = 2;
    public int BurstChangesMax { get; set; } = 3;
    public double CloseDistance { get; set; } = 7;
    public double BurstChanceClose { get; set; } = 45;
    public double BurstChanceFar { get; set; } = 15;
}

public sealed class CombatLeanFrame
{
    public CombatStepFrame Combat;

    public CombatLeanFrame()
        : this(new CombatStepFrame()) { }

    internal CombatLeanFrame(CombatStepFrame combat)
    {
        Combat = combat;
    }

    public bool NativeLeanEnabled = true;
    public bool NativeLeanOwned;
    public bool CornerPeek;
    public bool LeftSafe;
    public bool RightSafe;

    // Own head bone relative to the bot's root, not the enemy's head or aim.
    public double HeadLateral;
    public double SmoothedTilt;
    public double NativeTilt;
    public string HeadSource = "bone";
}

public sealed class CombatLeanTrace
{
    public string State = "hold";
    public string Target = "";
    public int Episode;
    public int Side;
    public int Requests;
    public int BurstChanges;
    public int BurstLimit;
    public double BurstChance;
    public double BurstRoll;
    public bool Selected;
    public bool HeadMotionObserved;
    public bool BurstAttempted;
}

// Evasion by native lean input. Cover is not a prerequisite and no opponent accuracy is changed.
public sealed class CombatLean
{
    public CombatLeanTrace? Trace { get; private set; }

    public bool Active
    {
        get { return Trace != null && Trace.State != "ended" && Trace.Selected; }
    }

    public double NextAttempt { get; private set; }
    public double Deadline { get; private set; }

    private double _last;
    private double _phaseEnd;
    private double _cooldown;
    private double _headMin;
    private double _headMax;
    private double _commandHead;
    private double _commandTilt;

    private int _episode;

    internal static string ContactGate(CombatStepFrame b, CombatLeanConfig c)
    {
        if (!c.Enabled || !b.Enabled || !b.Pmc || !b.Authority || !b.Active || b.Ghost)
        {
            return "lean-out-of-scope";
        }

        if (b.Action != "StandAndShoot" && b.Action != "DogFight")
        {
            return "lean-native-action-changed";
        }

        if ((!b.Visible && b.ContactAge >= 1) || string.IsNullOrEmpty(b.Target))
        {
            return "lean-no-personal-vision";
        }

        if (
            !Finite(b.Now)
            || b.Now < 0
            || !Finite(b.Distance)
            || b.Distance < c.MinDistance
            || b.Distance > c.MaxDistance
            || !Finite(b.ContactAge)
            || b.ContactAge < 0
            || !Point(b.Known)
        )
        {
            return "lean-invalid-observation";
        }

        return "";
    }

    public static string Gate(CombatLeanFrame f, CombatLeanConfig c)
    {
        var b = f.Combat;
        var contact = ContactGate(b, c);
        if (contact.Length > 0)
        {
            return contact;
        }

        if (!Finite(f.HeadLateral) || !Finite(f.SmoothedTilt))
        {
            return "lean-invalid-observation";
        }

        if (!f.NativeLeanEnabled)
        {
            return "lean-native-lean-priority";
        }

        if (f.CornerPeek)
        {
            return "lean-preserve-corner-peek";
        }

        if (b.Busy)
        {
            return "lean-native-priority";
        }

        if (b.Immobile)
        {
            return "lean-mobility-unavailable";
        }

        return "";
    }

    public bool Begin(
        CombatLeanFrame f,
        CombatLeanConfig c,
        double roll,
        double sideRoll,
        double burstRoll,
        double countRoll,
        double timingRoll,
        double cooldownRoll
    )
    {
        if (
            Active
            || !Finite(f.Combat.Now)
            || f.Combat.Now < NextAttempt
            || Gate(f, c).Length > 0
            || !Unit(roll)
            || !Unit(sideRoll)
            || !Unit(burstRoll)
            || !Unit(countRoll)
            || !Unit(timingRoll)
            || !Unit(cooldownRoll)
        )
        {
            return false;
        }

        double now = f.Combat.Now;
        _cooldown = 0;
        NextAttempt = now + _cooldown;
        Trace = new()
        {
            Episode = ++_episode,
            Target = f.Combat.Target,
            BurstChance = f.Combat.Distance <= c.CloseDistance ? c.BurstChanceClose : c.BurstChanceFar,
            BurstRoll = burstRoll * 100,
            BurstLimit = c.BurstChangesMin + (int)(countRoll * (c.BurstChangesMax - c.BurstChangesMin + 1)),
        };
        if (roll * 100 >= c.Chance)
        {
            End(now);
            return false;
        }

        Trace.Selected = true;
        _last = now;
        Deadline = double.PositiveInfinity;
        _headMin = _headMax = f.HeadLateral;
        int preferred = sideRoll < .5 ? -1 : 1;
        if (!Safe(preferred, f))
        {
            preferred = -preferred;
        }

        Command(preferred, now, Mix(c.HoldMin, c.HoldMax, timingRoll), f);
        return true;
    }

    public bool Observe(CombatLeanFrame f, CombatLeanConfig c, double timingRoll, double sideRoll)
    {
        if (!Active)
        {
            return false;
        }

        double now = f.Combat.Now;
        string why = Gate(f, c);
        if (why.Length > 0)
        {
            End(now);
            return false;
        }

        if (now < _last || !Unit(timingRoll) || !Unit(sideRoll))
        {
            End(now);
            return false;
        }

        if (f.Combat.Target != Trace!.Target)
        {
            End(now);
            return false;
        }

        if (now >= Deadline)
        {
            End(now);
            return false;
        }

        _last = now;
        // A desired side is never reported as a physical head displacement.
        _headMin = Math.Min(_headMin, f.HeadLateral);
        _headMax = Math.Max(_headMax, f.HeadLateral);
        if (
            f.HeadSource == _commandHeadSource
            && Math.Abs(f.SmoothedTilt - _commandTilt) >= .5
            && Math.Abs(f.HeadLateral - _commandHead) >= .02
        )
        {
            Trace.HeadMotionObserved = true;
        }

        if (now >= _phaseEnd)
        {
            if (Trace.State == "burst")
            {
                if (Trace.BurstChanges < Trace.BurstLimit && Safe(-Trace.Side, f))
                {
                    Trace.BurstChanges++;
                    Command(-Trace.Side, now, Mix(c.BurstIntervalMin, c.BurstIntervalMax, timingRoll), f);
                }
                else
                {
                    Trace.State = "hold";
                    _phaseEnd = now + Mix(c.HoldMin, c.HoldMax, timingRoll);
                }
            }
            else if (!Trace.BurstAttempted)
            {
                Trace.BurstAttempted = true;
                if (Trace.BurstRoll < Trace.BurstChance)
                {
                    Trace.State = "burst";
                    Trace.BurstChanges = 1;
                    Command(-Trace.Side, now, Mix(c.BurstIntervalMin, c.BurstIntervalMax, timingRoll), f);
                }
                else
                {
                    _phaseEnd = now + Mix(c.HoldMin, c.HoldMax, timingRoll);
                }
            }
            else
            {
                // Slow ordinary changes are distinct from the single short burst.
                if (sideRoll < .3 && Safe(-Trace.Side, f))
                {
                    Command(-Trace.Side, now, Mix(c.HoldMin, c.HoldMax, timingRoll), f);
                }
                else
                {
                    _phaseEnd = now + Mix(c.HoldMin, c.HoldMax, timingRoll);
                }
            }
        }

        return true;
    }

    private string _commandHeadSource = "";

    private void Command(int side, double now, double duration, CombatLeanFrame f)
    {
        Trace!.Side = side;
        Trace.Requests++;
        _commandHeadSource = f.HeadSource;
        _commandHead = f.HeadLateral;
        _commandTilt = f.SmoothedTilt;
        _phaseEnd = now + duration;
    }

    public void End(double now)
    {
        if (Trace == null || Trace.State == "ended")
        {
            return;
        }

        Trace.State = "ended";
        if (Finite(now))
        {
            NextAttempt = Math.Max(NextAttempt, now + _cooldown);
        }
    }

    private static bool Safe(int side, CombatLeanFrame f)
    {
        return side < 0 ? f.LeftSafe : f.RightSafe;
    }

    private static bool Point(ContactPoint p)
    {
        return Finite(p.X) && Finite(p.Y) && Finite(p.Z);
    }

    private static bool Unit(double x)
    {
        return Finite(x) && x >= 0 && x < 1;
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
