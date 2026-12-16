using System;

namespace SAIN.SAINComponent.Classes.Tactics.Contact;

public sealed class HoldAngleConfig
{
    public bool Enabled { get; set; } = true;
    public bool AdjustPose { get; set; } = true;
    public double Delay { get; set; } = 1;
    public double MaxStep { get; set; } = 1.5;
    public double Spacing { get; set; } = .3;
    public double Limit { get; set; } = 4;
    public double Refresh { get; set; } = .25;
    public double Retry { get; set; } = 8;
    public double RepeatRetry { get; set; } = 15;

    public void Validate()
    {
        TacticValue.Range(Delay, .5, 3, nameof(Delay));
        TacticValue.Range(MaxStep, .3, 2, nameof(MaxStep));
        TacticValue.Range(Spacing, .2, .5, nameof(Spacing));
        TacticValue.Range(Limit, 1, 6, nameof(Limit));
        TacticValue.Range(Refresh, .1, .5, nameof(Refresh));
        TacticValue.Range(Retry, 4, 30, nameof(Retry));
        TacticValue.Range(RepeatRetry, 8, 60, nameof(RepeatRetry));
        if (RepeatRetry < Retry || Spacing > MaxStep)
        {
            throw new ArgumentException("Hold angle retry/spacing order is invalid.");
        }
    }
}

public sealed class HoldAngleFrame
{
    public double Now;
    public double HoldStarted;
    public double ObservedAt;
    public double GeometryAt;
    public double Pose;
    public double Speed;
    public string Target = "";
    public string Source = "";
    public string Block = "";
    public ContactPoint Position;
    public ContactPoint Known;
    public bool EyesClear;
    public bool MuzzleClear;
    public bool RouteOwned = true;
}

public sealed class HoldAngleCandidate
{
    public string Id = "";
    public string Reason = "";
    public ContactPoint Position;
    public double Pose;
    public double Cost;
    public bool Safe;
}

public sealed class HoldAngleTrace
{
    public int Episode;
    public string State = "planning";
    public string Reason = "hold-angle-blocked";
    public string Target = "";
    public string Source = "";
    public string Candidate = "none";
    public double ContactAge;
    public double Remaining;
    public double ValidFor;
    public double KnownX;
    public double KnownY;
    public double KnownZ;
    public double AimX;
    public double AimY;
    public double AimZ;
    public double OriginX;
    public double OriginY;
    public double OriginZ;
    public double X;
    public double Y;
    public double Z;
    public double RequestedPose;
    public double ObservedPose;
    public double Distance;
    public bool PoseRequested;
    public bool MoveRequested;
    public bool Arrived;
    public bool EyesClear;
    public bool MuzzleClear;
    public string[] Alternatives = Array.Empty<string>();
}

// One correction per Hold opportunity. No random rolls, hidden transforms or Unity dependencies.
public sealed class HoldAngle
{
    public readonly PreparationWait Preparation = new();

    public HoldAngleTrace? Trace { get; private set; }

    public bool Active
    {
        get { return Trace?.State is "planning" or "adjusting" or "watching"; }
    }

    public ContactPoint Origin { get; private set; }
    public ContactPoint Goal { get; private set; }
    public double Pose { get; private set; }
    public double NextAttempt { get; private set; }
    private double _hold;
    private double _deadline;
    private double _last;
    private double _basePose;
    private double _lastHold = -1;
    private string _lastTarget = "";
    private string _failedTarget = "";
    private ContactPoint _failedPosition;
    private ContactPoint _failedKnown;
    private int _failures;
    private int _episode;

    public static string Gate(HoldAngleFrame f, HoldAngleConfig c)
    {
        if (!c.Enabled)
        {
            return "hold-angle-disabled";
        }
        if (f.Block.Length > 0)
        {
            return f.Block;
        }
        if (f.Target.Length == 0)
        {
            return "hold-angle-no-personal-evidence";
        }
        if (
            !TacticValue.Finite(f.Now)
            || !TacticValue.Finite(f.HoldStarted)
            || !TacticValue.Finite(f.ObservedAt)
            || f.HoldStarted < 0
            || f.ObservedAt < 0
            || f.Now < f.HoldStarted
            || f.Now < f.ObservedAt
            || !CornerChase.Point(f.Position)
            || !CornerChase.Point(f.Known)
            || !TacticValue.Finite(f.Pose)
            || f.Pose < 0
            || f.Pose > 1
            || !TacticValue.Finite(f.Speed)
            || f.Speed < 0
        )
        {
            return "hold-angle-invalid-evidence";
        }
        return "";
    }

    public bool Begin(HoldAngleFrame f, HoldAngleConfig c)
    {
        if (Active || Gate(f, c).Length > 0 || f.Now - f.HoldStarted < c.Delay)
        {
            return false;
        }
        Preparation.Clear();
        Origin = Goal = f.Position;
        Pose = _basePose = f.Pose;
        _hold = _lastHold = f.HoldStarted;
        _lastTarget = f.Target;
        _last = f.Now;
        _deadline = f.Now + c.Limit;
        Trace = new()
        {
            Episode = ++_episode,
            Target = f.Target,
            Source = f.Source,
            OriginX = Origin.X,
            OriginY = Origin.Y,
            OriginZ = Origin.Z,
            X = Origin.X,
            Y = Origin.Y,
            Z = Origin.Z,
            RequestedPose = Pose,
        };
        UpdateTrace(f);
        return true;
    }

    public void SourceObservation(bool moving, bool standing, ContactPoint goal, int tries)
    {
        if (!Active)
        {
            return;
        }
        Goal = goal;
        Pose = standing ? 1 : _basePose;
        Trace!.State = moving ? "adjusting" : "watching";
        Trace.Reason =
            moving ? "hold-angle-step-to-opening"
            : standing ? "hold-angle-stand-to-see"
            : "hold-angle-watch-corner";
        Trace.MoveRequested = moving;
        Trace.PoseRequested = standing;
        Trace.Arrived = !moving;
        Trace.X = goal.X;
        Trace.Y = goal.Y;
        Trace.Z = goal.Z;
        Trace.Candidate = "peek-try-" + tries;
        Trace.RequestedPose = Pose;
        Trace.ValidFor = .3;
        Trace.Remaining = 0;
    }

    public void Requested(bool pose, bool move)
    {
        if (!Active)
        {
            return;
        }
        Trace!.PoseRequested |= pose;
        Trace.MoveRequested |= move;
    }

    public void End(string reason, HoldAngleFrame f, HoldAngleConfig c, bool failed)
    {
        if (!Active)
        {
            return;
        }
        UpdateTrace(f);
        Trace!.State = "ended";
        Trace.Reason = reason;
        Trace.Remaining = Trace.ValidFor = 0;
    }

    private void UpdateTrace(HoldAngleFrame f)
    {
        var t = Trace!;
        if (TacticValue.Finite(f.Now) && TacticValue.Finite(f.ObservedAt))
        {
            t.ContactAge = Math.Max(0, f.Now - f.ObservedAt);
        }
        if (f.Source is "personal-vision" or "personal-hearing")
        {
            t.Source = f.Source;
        }
        if (CornerChase.Point(f.Known))
        {
            t.KnownX = f.Known.X;
            t.KnownY = f.Known.Y;
            t.KnownZ = f.Known.Z;
        }
        if (TacticValue.Finite(f.Pose))
        {
            t.ObservedPose = Math.Max(0, Math.Min(1, f.Pose));
        }
        if (CornerChase.Point(f.Position))
        {
            t.Distance = (f.Position - Origin).Length;
        }
        t.EyesClear = f.EyesClear;
        t.MuzzleClear = f.MuzzleClear;
        t.Remaining = 0;
        t.ValidFor = Active ? .3 : 0;
    }
}
