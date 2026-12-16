using System;

namespace SAIN.SAINComponent.Classes.Tactics.Contact;

public sealed class HoldAngleConfig
{
    public bool Enabled { get; set; } = true;
    public bool AdjustPose { get; set; } = true;
    public double Delay { get; set; } = 1;
    public double MaxStep { get; set; } = 1.5;
}

public sealed class HoldAngleFrame
{
    public double Now;
    public double HoldStarted;
    public double ObservedAt;
    public double Pose;
    public double Speed;
    public string Target = "";
    public string Block = "";
    public ContactPoint Position;
    public ContactPoint Known;
}

public sealed class HoldAngleTrace
{
    public string State = "planning";
    public string Candidate = "none";
    public bool PoseRequested;
    public bool MoveRequested;
    public bool Arrived;
}

// One correction per Hold opportunity. No random rolls, hidden transforms or Unity dependencies.
public sealed class HoldAngle
{
    public HoldAngleTrace? Trace { get; private set; }

    public bool Active
    {
        get { return Trace?.State is "planning" or "adjusting" or "watching"; }
    }

    public double Pose { get; private set; }

    private double _basePose;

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

        Pose = _basePose = f.Pose;
        Trace = new();
        return true;
    }

    public void SourceObservation(bool moving, bool standing, int tries)
    {
        if (!Active)
        {
            return;
        }

        Pose = standing ? 1 : _basePose;
        Trace!.State = moving ? "adjusting" : "watching";
        Trace.MoveRequested = moving;
        Trace.PoseRequested = standing;
        Trace.Arrived = !moving;
        Trace.Candidate = "peek-try-" + tries;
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

    public void End()
    {
        if (!Active)
        {
            return;
        }

        Trace!.State = "ended";
    }
}
