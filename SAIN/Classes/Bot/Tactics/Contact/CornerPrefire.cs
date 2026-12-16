using System;

namespace SAIN.SAINComponent.Classes.Tactics.Contact;

public sealed class CornerPrefireConfig
{
    public bool Enabled { get; set; } = true;
    public double Chance { get; set; } = 60;
    public double ObservationMaxAge { get; set; } = 2.5;
    public double KnownCornerDistance { get; set; } = 3;
    public double FireCornerDistance { get; set; } = 4;
    public int AutomaticRounds { get; set; } = 4;
    public int SingleRounds { get; set; } = 1;
    public double FireLimit { get; set; } = 1.5;
    public int StartRounds { get; set; } = 10;
    public double StartPercent { get; set; } = 40;
    public int ReserveRounds { get; set; } = 5;
    public double ReservePercent { get; set; } = 30;

    public void Validate()
    {
        void R(double n, double min, double max)
        {
            if (!TacticValue.Finite(n) || n < min || n > max)
            {
                throw new ArgumentException("Corner prefire: invalid limit.");
            }
        }

        R(Chance, 0, 100);
        R(ObservationMaxAge, .5, 3);
        R(KnownCornerDistance, .5, 4);
        R(FireCornerDistance, 1, 5);
        R(AutomaticRounds, 1, 6);
        R(SingleRounds, 1, 1);
        R(FireLimit, .1, 1.5);
        R(StartRounds, 1, 30);
        R(StartPercent, 10, 100);
        R(ReserveRounds, 1, 20);
        R(ReservePercent, 10, 90);
        if (StartRounds <= ReserveRounds || StartPercent <= ReservePercent)
        {
            throw new ArgumentException("Corner prefire: start ammunition must exceed reserve.");
        }
    }

    public int Start(int capacity)
    {
        return Math.Max(StartRounds, (int)Math.Ceiling(capacity * StartPercent / 100));
    }

    public int Reserve(int capacity)
    {
        return Math.Max(ReserveRounds, (int)Math.Ceiling(capacity * ReservePercent / 100));
    }
}

public sealed class CornerPrefireFrame
{
    public double Now;
    public double SeenAt;
    public double ParentDeadline;
    public double CornerDistance;
    public double KnownCornerDistance;
    public int ParentEpisode;
    public int Ammo;
    public int Capacity;
    public string Target = "";
    public string Weapon = "";
    public string Mode = "";
    public string ParentStyle = "pie";
    public string Block = "";
    public ContactPoint Known;
    public ContactPoint Aim;
    public bool ParentActive;
    public bool Automatic;
    public bool Clear;
    public bool AllySafe = true;
    public bool Aligned;
    public bool Fresh = true;
}

public sealed class CornerPrefireTrace
{
    public string State = "waiting";
    public string Reason = "prefire-selected";
    public string Target = "";
    public string Weapon = "";
    public string Mode = "";
    public string Action = "RushEnemy";
    public string Source = "personal-vision";
    public int Episode;
    public int ParentEpisode;
    public int AmmoStart;
    public int Ammo;
    public int Capacity;
    public int Reserve;
    public int Quota;
    public int ActualShots;
    public double Chance;
    public double Roll;
    public double Remaining;
    public double ValidFor;
    public double ContactAge;
    public double CornerDistance;
    public double KnownCornerDistance;
    public double KnownX;
    public double KnownY;
    public double KnownZ;
    public double AimX;
    public double AimY;
    public double AimZ;
    public double FireElapsed;
    public bool Selected;
    public bool Requested;
    public bool Accepted;
    public bool Clear;
    public bool AllySafe;
    public bool Aligned;
    public string[] Alternatives = Array.Empty<string>();
}

// M05 owns the route and its retry cooldown. M06 consumes that opportunity once and only owns a short firing lease.
public sealed class CornerPrefire
{
    public CornerPrefireTrace? Trace { get; private set; }

    public bool Active
    {
        get { return Trace is { Selected: true } && Trace.State != "ended"; }
    }

    public double Deadline { get; private set; }
    private int _consumed = -1;
    private int _episode;
    private double _seenAt;
    private double _last;
    private double _fireAt = -1;
    private double _fireLimit;

    public bool Begin(CornerPrefireFrame f, CornerPrefireConfig c, double roll)
    {
        if (Active || !f.ParentActive || f.ParentEpisode == _consumed)
        {
            return false;
        }
        _consumed = f.ParentEpisode;
        _seenAt = f.SeenAt;
        _last = f.Now;
        _fireAt = -1;
        Trace = new()
        {
            Episode = ++_episode,
            ParentEpisode = f.ParentEpisode,
            Target = f.Target,
            Weapon = f.Weapon,
            Mode = f.Mode,
            Chance = c.Chance,
            Roll = TacticValue.Finite(roll) ? Math.Max(0, Math.Min(99.999999, roll * 100)) : 0,
            AmmoStart = Math.Max(0, f.Ammo),
            Capacity = Math.Max(0, f.Capacity),
            Reserve = c.Reserve(Math.Max(0, f.Capacity)),
            Quota = f.Automatic ? c.AutomaticRounds : c.SingleRounds,
            KnownX = f.Known.X,
            KnownY = f.Known.Y,
            KnownZ = f.Known.Z,
            AimX = f.Aim.X,
            AimY = f.Aim.Y,
            AimZ = f.Aim.Z,
            Alternatives = new[]
            {
                "Continue M05 walking approach without prefire",
                "Reacquired contact: yield to native SAIN shooting",
                "Jump approach: prefire excluded",
            },
        };
        Deadline = f.ParentDeadline;
        Snapshot(f);
        string gate = Gate(f, c);
        if (gate.Length == 0 && f.Ammo < c.Start(f.Capacity))
        {
            gate = "prefire-start-ammo";
        }
        // Style has already been drawn by CornerChase; no second independent roll.
        if (gate.Length > 0)
        {
            End(gate);
            return false;
        }
        Trace.Selected = true;
        Snapshot(f);
        return true;
    }

    private string Gate(CornerPrefireFrame f, CornerPrefireConfig c)
    {
        if (!c.Enabled)
        {
            return "prefire-disabled";
        }
        if (!f.ParentActive || f.ParentEpisode != Trace!.ParentEpisode)
        {
            return "prefire-parent-ended";
        }
        if (f.ParentStyle != "prefire")
        {
            return "prefire-other-style";
        }
        if (f.Block.Length > 0)
        {
            return f.Block;
        }
        if (f.Target != Trace.Target || f.Weapon != Trace.Weapon || f.Mode != Trace.Mode)
        {
            return "prefire-contact-or-weapon-changed";
        }
        if (
            f.Target.Length == 0
            || f.Weapon.Length == 0
            || !TacticValue.Finite(f.Now)
            || !TacticValue.Finite(_seenAt)
            || _seenAt < 0
            || f.Now < _seenAt
            || !TacticValue.Finite(f.ParentDeadline)
            || !CornerChase.Point(f.Aim)
            || !CornerChase.Point(f.Known)
            || !TacticValue.Finite(f.CornerDistance)
            || f.CornerDistance < 0
            || !TacticValue.Finite(f.KnownCornerDistance)
            || f.KnownCornerDistance < 0
        )
        {
            return "prefire-invalid-evidence";
        }

        if (f.Capacity <= 0 || f.Ammo <= Trace.Reserve)
        {
            return "prefire-ammo-reserve";
        }
        // ManualShoot performs the source friendly-fire check.
        if (f.Now >= Deadline)
        {
            return "prefire-window-expired";
        }
        return "";
    }

    public bool Observe(CornerPrefireFrame f, CornerPrefireConfig c)
    {
        if (!Active)
        {
            return false;
        }
        Snapshot(f);
        string gate = Gate(f, c);
        if (gate.Length == 0 && f.Now < _last)
        {
            gate = "prefire-callback-expired";
        }

        if (gate.Length > 0)
        {
            End(gate);
            return false;
        }
        _last = f.Now;
        if (!Trace!.Requested)
        {
            Trace.Reason =
                !f.Fresh ? "prefire-awaiting-safety"
                : !f.Clear ? "prefire-awaiting-muzzle-clear"
                : f.CornerDistance > c.FireCornerDistance ? "prefire-approaching-corner"
                : !f.Aligned ? "prefire-aiming"
                : "prefire-ready";
        }
        return true;
    }

    public bool Request(CornerPrefireFrame f, CornerPrefireConfig c)
    {
        if (!Observe(f, c) || f.CornerDistance > c.FireCornerDistance)
        {
            return false;
        }
        if (_fireAt < 0 && f.Ammo < c.Start(f.Capacity))
        {
            End("prefire-start-ammo");
            return false;
        }
        Trace!.Requested = true;
        Trace.State = "firing";
        Trace.Reason = "prefire-shot-requested";
        _fireLimit = c.FireLimit;
        Snapshot(f);
        return true;
    }

    // A native request may synchronously emit the shot callback before returning its acceptance.
    public bool AuthorizeRequest(CornerPrefireFrame f, CornerPrefireConfig c)
    {
        if (!Active || Trace!.Requested != true)
        {
            return false;
        }
        return Observe(f, c);
    }

    public void Result(bool accepted)
    {
        if (Trace?.Requested != true)
        {
            return;
        }
        Trace.Accepted = accepted;
        if (accepted)
        {
            if (_fireAt < 0)
            {
                _fireAt = _last;
                Deadline = Math.Min(Deadline, _last + _fireLimit);
            }
        }
        else
        {
            Trace.Requested = false;
            Trace.State = "waiting";
            Trace.Reason = "prefire-native-retry";
        }
    }

    public void Shot(CornerPrefireFrame f, CornerPrefireConfig c)
    {
        if (!Active || Trace!.Requested != true)
        {
            return;
        }
        Trace.ActualShots++;
        Snapshot(f);
        if (f.Ammo <= Trace.Reserve)
        {
            End("prefire-ammo-reserve");
        }
        else if (Observe(f, c))
        {
            Trace.Reason = "prefire-shot-observed";
        }
    }

    private void Snapshot(CornerPrefireFrame f)
    {
        var t = Trace!;
        t.Ammo = Math.Max(0, f.Ammo);
        t.ContactAge = Math.Max(0, f.Now - _seenAt);
        t.CornerDistance = f.CornerDistance;
        t.KnownCornerDistance = f.KnownCornerDistance;
        t.Clear = f.Clear;
        t.AllySafe = f.AllySafe;
        t.Aligned = f.Aligned;
        t.Remaining = Active ? Math.Max(0, Deadline - f.Now) : 0;
        t.ValidFor = Math.Min(.2, t.Remaining);
        t.FireElapsed = _fireAt >= 0 ? Math.Max(0, f.Now - _fireAt) : 0;
    }

    public void End(string reason)
    {
        if (Trace == null || Trace.State == "ended")
        {
            return;
        }
        Trace.State = "ended";
        Trace.Reason = reason;
        Trace.Remaining = Trace.ValidFor = 0;
    }
}
