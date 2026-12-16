using System;
using System.Collections.Generic;

namespace SAIN.SAINComponent.Classes.Tactics.Contact;

public sealed class TacticalJumpConfig
{
    public bool Enabled { get; set; } = true;
    public bool NativeRush { get; set; } = true;
    public double AirShotChance { get; set; } = 25;
    public double RushMinSpeed { get; set; } = 2;

    // Extra floor only. Native stamina permissions and stricter feature floors always apply.
    public double MinimumStamina { get; set; } = 0;
    public double TakeoffTimeout { get; set; } = .5;
    public double SafetyRefresh { get; set; } = .1;

    public void Validate()
    {
        TacticValue.Range(AirShotChance, 0, 100, nameof(AirShotChance));
        TacticValue.Range(RushMinSpeed, 1, 5, nameof(RushMinSpeed));
        TacticValue.Range(MinimumStamina, 0, 90, nameof(MinimumStamina));
        TacticValue.Range(TakeoffTimeout, .1, 1, nameof(TakeoffTimeout));
        TacticValue.Range(SafetyRefresh, .05, .2, nameof(SafetyRefresh));
    }
}

public sealed class TacticalJumpFrame
{
    public double Now;
    public double Speed;
    public double ForwardSpeed;
    public double MinSpeed;
    public double Stamina;
    public double MinStamina;
    public double GeometryAge;
    public string Feature = "";
    public string Kind = "";
    public string Target = "";
    public string Action = "";
    public string Block = "";
    public string ClearanceDetail = "";
    public bool Grounded;
    public bool CanJump;
    public bool Clearance;
    public ContactPoint Position;
    public ContactPoint Landing;
}

public sealed class TacticalJumpTrace
{
    public string State = "refused";
    public string Reason = "";
    public string SourceFeature = "";
    public string Kind = "";
    public string Target = "";
    public string Action = "";
    public string LastRefusal = "";
    public string ClearanceDetail = "";
    public double GeometryAge;
    public double ValidFor;
    public double Speed;
    public double ForwardSpeed;
    public double MinimumSpeed;
    public double Stamina;
    public double MinimumStamina;
    public double Chance;
    public double Roll = -1;
    public double Elapsed;
    public double X;
    public double Y;
    public double Z;
    public double LandingX;
    public double LandingY;
    public double LandingZ;
    public int Attempt;
    public int ConcurrentRefusals;
    public int AirShots;
    public int GroundShots;
    public bool Requested;
    public bool Accepted;
    public bool TakeoffObserved;
    public bool LandingObserved;
    public bool Grounded;
    public bool AirShotAllowed;
    public bool FireHeld;
    public bool StyleCached;
    public string[] Alternatives = Array.Empty<string>();
}

// One flight per actor; a bounded style history stores IDs/booleans only, never raid objects.
public sealed class TacticalJumpPolicy
{
    private readonly Dictionary<string, (bool Allowed, double Roll)> _styles = new(StringComparer.Ordinal);
    private const int StyleCapacity = 64;
    private double _acceptedAt = -1000;
    private double _lastAccepted = -1000;
    private double _lastTime = -1;
    private ContactPoint _lastTakeoff;
    private bool _hasTakeoff;
    private int _attempt;
    public TacticalJumpTrace? Trace { get; private set; }

    public bool Active
    {
        get { return Trace?.State is "requested" or "pending" or "airborne"; }
    }

    public bool HoldFire
    {
        get { return Trace?.Accepted == true && _lastTime >= _acceptedAt && _lastTime - _acceptedAt < .55 && !Trace.AirShotAllowed; }
    }

    public int StyleCount
    {
        get { return _styles.Count; }
    }

    private static readonly string[] _choices =
    {
        "Jump after real run-up and fresh safe clearance",
        "Continue on foot if the jump is refused",
        "Air fire permission keeps all native aiming and shooting checks",
        "Hold fire until observed landing for the other styles",
    };

    public static string Gate(TacticalJumpFrame f, TacticalJumpConfig c)
    {
        if (!c.Enabled)
        {
            return "jump-control-disabled";
        }
        if (f.Block.Length > 0)
        {
            return f.Block;
        }
        if (
            f.Feature != "D02"
            && f.Feature != "M03"
            && f.Feature != "M05"
            && f.Feature != "M11"
            && f.Feature != "M14"
            && f.Feature != "SAIN"
        )
        {
            return "jump-unknown-source";
        }
        if (f.Feature == "SAIN" && !c.NativeRush)
        {
            return "jump-native-rush-disabled";
        }
        if (f.Target.Length == 0 || f.Kind.Length == 0)
        {
            return "jump-missing-context";
        }
        if (
            !Finite(f.Now)
            || !Finite(f.Speed)
            || !TacticValue.Finite(f.ForwardSpeed)
            || !Finite(f.MinSpeed)
            || f.MinSpeed <= 0
            || !Finite(f.Stamina)
            || f.Stamina > 100
            || !Finite(f.MinStamina)
            || f.MinStamina > 100
            || !Finite(f.GeometryAge)
            || !CornerChase.Point(f.Position)
            || !CornerChase.Point(f.Landing)
        )
        {
            return "jump-invalid-evidence";
        }
        if (!f.Grounded)
        {
            return "jump-not-grounded";
        }
        if (!f.CanJump)
        {
            return "jump-native-permission-refused";
        }
        if (f.Speed < f.MinSpeed || f.ForwardSpeed < f.MinSpeed)
        {
            return "jump-insufficient-directional-speed";
        }

        if (!f.Clearance)
        {
            return "jump-clearance-unavailable";
        }
        return "";
    }

    public bool Request(TacticalJumpFrame f, TacticalJumpConfig c, Func<double> random)
    {
        if (Active)
        {
            Trace!.ConcurrentRefusals++;
            Trace.LastRefusal = "jump-already-in-flight-or-requested";
            return false;
        }
        string reason = Gate(f, c);
        if (reason.Length == 0 && f.Now < _lastTime)
        {
            reason = "jump-clock-reset";
        }
        if (reason.Length == 0 && f.Now - _lastAccepted < .5)
        {
            reason = "jump-native-retry-delay";
        }
        // Directional speed alone could be reported while colliding with a wall.

        Trace = new()
        {
            Attempt = ++_attempt,
            Reason = reason,
            SourceFeature = f.Feature,
            Kind = f.Kind,
            Target = f.Target,
            Action = f.Action,
            Grounded = f.Grounded,
            Speed = Safe(f.Speed),
            ForwardSpeed = Safe(f.ForwardSpeed),
            MinimumSpeed = Safe(f.MinSpeed),
            ClearanceDetail = f.ClearanceDetail,
            GeometryAge = Safe(f.GeometryAge),
            Stamina = Safe(f.Stamina),
            MinimumStamina = Math.Max(c.MinimumStamina, Safe(f.MinStamina)),
            Chance = c.AirShotChance,
            X = Safe(f.Position.X),
            Y = Safe(f.Position.Y),
            Z = Safe(f.Position.Z),
            LandingX = Safe(f.Landing.X),
            LandingY = Safe(f.Landing.Y),
            LandingZ = Safe(f.Landing.Z),
            Alternatives = _choices,
        };
        if (reason.Length > 0)
        {
            return false;
        }
        if (_styles.TryGetValue(f.Target, out var style))
        {
            Trace.StyleCached = true;
        }
        else
        {
            double roll = random();
            if (!TacticValue.Finite(roll) || roll < 0 || roll >= 1)
            {
                Trace.Reason = "jump-invalid-style-roll";
                return false;
            }
            style = (roll * 100 < c.AirShotChance, roll * 100);
            _styles.Add(f.Target, style);
        }
        Trace.Roll = style.Roll;
        Trace.AirShotAllowed = style.Allowed;
        Trace.Requested = true;
        Trace.State = "requested";
        Trace.Reason = "jump-authorized";
        Trace.ValidFor = .25;
        _lastTime = f.Now;
        return true;
    }

    public void Result(bool accepted, double now)
    {
        if (Trace?.State != "requested")
        {
            return;
        }
        Trace.Accepted = accepted;
        Trace.State = accepted ? "pending" : "refused";
        Trace.Reason = accepted ? "jump-accepted-awaiting-takeoff" : "jump-native-refused";
        Trace.ValidFor = accepted ? .25 : 0;
        if (accepted)
        {
            _acceptedAt = _lastAccepted = now;
        }
    }

    public bool Observe(bool grounded, double now, ContactPoint position, double speed, double stamina, TacticalJumpConfig c)
    {
        if (!Active)
        {
            if (Finite(now))
            {
                _lastTime = now;
            }
            return false;
        }
        var t = Trace!;
        string previous = t.State;
        if (!Finite(now) || now < _lastTime || !CornerChase.Point(position) || !Finite(speed) || !Finite(stamina) || stamina > 100)
        {
            End("jump-observation-invalid");
            return true;
        }
        _lastTime = now;
        t.Grounded = grounded;
        t.Speed = speed;
        t.Stamina = stamina;
        t.Elapsed = Math.Max(0, now - _acceptedAt);
        if (t.Accepted && t.State == "pending" && !grounded)
        {
            t.TakeoffObserved = true;
            t.State = "airborne";
            t.Reason = "jump-takeoff-observed";
            _hasTakeoff = true;
            _lastTakeoff = position;
        }
        if (t.State == "airborne" && grounded)
        {
            t.LandingObserved = true;
            t.State = "landed";
            t.Reason = "jump-landed-native-fire-restored";
        }
        if (t.State == "pending" && now - _acceptedAt > c.TakeoffTimeout)
        {
            t.State = "ended";
            t.Reason = "jump-takeoff-not-observed";
        }
        t.FireHeld = HoldFire;
        t.ValidFor = Active ? .25 : 0;
        return previous != t.State;
    }

    public void Shot(bool grounded, double now)
    {
        if (Trace == null || !Trace.Accepted || !Finite(now) || now < _acceptedAt || now - _acceptedAt > 2.5)
        {
            return;
        }
        if (grounded)
        {
            Trace.GroundShots++;
        }
        else
        {
            Trace.AirShots++;
        }
    }

    public void End(string reason)
    {
        _acceptedAt = -1000;
        if (Trace != null)
        {
            Trace.State = "ended";
            Trace.Reason = reason;
            Trace.ValidFor = 0;
            Trace.FireHeld = false;
        }
    }

    public void Clear(string reason)
    {
        End(reason);
        _styles.Clear();
        _hasTakeoff = false;
        _lastAccepted = -1000;
        _lastTime = -1;
    }

    private static bool Finite(double v)
    {
        return TacticValue.Finite(v) && v >= 0;
    }

    private static double Safe(double v)
    {
        return TacticValue.Finite(v) ? v : 0;
    }

    private static double FlatDistance(ContactPoint a, ContactPoint b)
    {
        return Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
    }
}
