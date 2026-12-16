using System;

namespace SAIN.SAINComponent.Classes.Tactics.Contact;

public sealed class AngleWatchConfig
{
    public bool Enabled { get; set; } = true;
    public bool WallCorrection { get; set; } = true;
    public double StillWall { get; set; } = 4;
    public double HoldMinimum { get; set; } = 1.2;
    public double Refresh { get; set; } = .25;
    public double PitchLimit { get; set; } = 10;
}

public sealed class AngleCandidate
{
    public string Id = "";
    public string Kind = "";
    public ContactPoint Aim;
    public bool Clear;
    public bool Elevation;
}

public sealed class AngleWatchFrame
{
    public double Now;
    public double ObservedAt;
    public string Target = "";
    public string Source = "";
    public string Action = "";
    public string Block = "";
    public ContactPoint Known;
    public ContactPoint Position;
    public ContactPoint Origin;
    public ContactPoint NativeDirection;
    public ContactPoint ObservedDirection;
    public bool WallBlocked;
    public AngleCandidate[] Candidates = Array.Empty<AngleCandidate>();
}

public sealed class AngleWatchTrace
{
    public string State = "watching";
    public string Target = "";
    public string Source = "";
    public string Action = "";
    public string Candidate = "";
    public string Kind = "";
}

// Detached inputs only. This feature requests orientation, never firing or a path.
public sealed class AngleWatch
{
    public AngleWatchTrace? Trace { get; private set; }

    public bool Active
    {
        get { return Trace?.State == "watching"; }
    }

    public ContactPoint Aim { get; private set; }

    private double _selectedAt;
    private double _last;

    public static string Gate(AngleWatchFrame f, AngleWatchConfig c)
    {
        if (!c.Enabled)
        {
            return "angle-disabled";
        }

        if (f.Block.Length > 0)
        {
            return f.Block;
        }

        if (f.Target.Length == 0 || f.Action.Length == 0)
        {
            return "angle-no-contact-or-action";
        }

        if (
            !TacticValue.Finite(f.Now)
            || !TacticValue.Finite(f.ObservedAt)
            || f.ObservedAt < 0
            || f.Now < f.ObservedAt
            || !CornerChase.Point(f.Known)
            || !CornerChase.Point(f.Position)
            || !CornerChase.Point(f.Origin)
            || !f.NativeDirection.Finite
            || f.NativeDirection.Length < .1
            || !f.ObservedDirection.Finite
            || f.ObservedDirection.Length < .1
        )
        {
            return "angle-invalid-evidence";
        }

        return "";
    }

    public bool Tick(AngleWatchFrame f, AngleWatchConfig c)
    {
        string gate = Gate(f, c);
        if (gate.Length > 0)
        {
            End();
            return false;
        }

        if (Active && (f.Target != Trace!.Target || f.Source != Trace.Source || f.Action != Trace.Action || f.Now < _last))
        {
            End();
        }

        AngleCandidate? chosen = null;
        // Hold only while the exact angle remains safe; newly blocked geometry cancels the hold immediately.
        foreach (var a in f.Candidates)
        {
            if (!a.Clear || !CornerChase.Point(a.Aim) || (a.Aim - f.Origin).Length < .5)
            {
                continue;
            }

            if (!a.Elevation && Math.Abs(Pitch(a.Aim - f.Origin)) > c.PitchLimit + .01)
            {
                continue;
            }

            if (a.Kind == "wall" && !c.WallCorrection || a.Kind == "wall" && !f.WallBlocked)
            {
                continue;
            }

            if (a.Kind != "corner" && a.Kind != "wall" && a.Kind != "pitch")
            {
                continue;
            }

            if (chosen == null)
            {
                chosen = a;
            }

            if (Active && a.Id == Trace!.Candidate && (a.Aim - Aim).Length < .4 && f.Now - _selectedAt < c.HoldMinimum)
            {
                chosen = a;
                break;
            }
        }

        if (chosen == null)
        {
            End();
            if (Trace == null || Trace.Target != f.Target)
            {
                Trace = new()
                {
                    State = "ended",
                    Target = f.Target,
                    Source = f.Source,
                    Action = f.Action,
                    Candidate = "none",
                    Kind = "none",
                };
            }

            return false;
        }

        if (!Active)
        {
            _selectedAt = f.Now;
            Trace = new()
            {
                Target = f.Target,
                Source = f.Source,
                Action = f.Action,
            };
        }

        if (Trace!.Candidate != chosen.Id)
        {
            _selectedAt = f.Now;
        }

        Aim = chosen.Aim;
        _last = f.Now;
        var t = Trace;
        t.Candidate = chosen.Id;
        t.Kind = chosen.Kind;
        t.State = "watching";
        return true;
    }

    public void End()
    {
        if (!Active)
        {
            return;
        }

        Trace!.State = "ended";
    }

    public static double Pitch(ContactPoint p)
    {
        return Math.Atan2(p.Y, Math.Sqrt(p.X * p.X + p.Z * p.Z)) * 180 / Math.PI;
    }
}
