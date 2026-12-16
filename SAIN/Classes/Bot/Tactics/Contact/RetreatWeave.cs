using System;

namespace SAIN.SAINComponent.Classes.Tactics.Contact;

internal struct RetreatMotion
{
    private ContactPoint previous;
    private ContactPoint axis;
    private double last;
    private double distance;
    private int requested;
    private int confirmed;

    internal bool Record(double now, ContactPoint position, ContactPoint forward, int side, out double lateral)
    {
        bool switched = false;
        double dt = now - last;
        var step = position - previous;
        if (requested == 0 || dt < 0 || dt > .25 || forward.Dot(axis) < .866 || step.Dot(step) > (12 * dt + .1) * (12 * dt + .1))
        {
            distance = 0;
            confirmed = 0;
        }
        else if (dt > 0)
        {
            double across = axis.Z * step.X - axis.X * step.Z;
            if (step.Dot(axis) > 0)
            {
                distance = Math.Max(0, distance + across * requested);
            }
            if (distance >= .2)
            {
                switched = confirmed != 0 && confirmed != requested;
                confirmed = requested;
            }
        }
        lateral = distance * requested;
        if (side != requested)
        {
            distance = 0;
        }
        last = now;
        axis = forward;
        previous = position;
        requested = side;
        return switched;
    }
}

public sealed class RetreatWeaveConfig
{
    public bool Enabled { get; set; } = true;
    public bool Weave { get; set; } = true;
    public bool HeadDown { get; set; } = true;
    public bool Jumps { get; set; } = true;
    public double Angle { get; set; } = 30;
    public double SwitchMin { get; set; } = .45;
    public double SwitchMax { get; set; } = .8;
    public double Pitch { get; set; } = 55;
    public double Distance { get; set; } = 80;
    public double SwitchJumpChance { get; set; } = 20;
    public double LandingJumpChance { get; set; } = 60;
    public double JumpMinSpeed { get; set; } = 3.8;
    public double Refresh { get; set; } = .1;

    public void Validate()
    {
        TacticValue.Range(Angle, 5, 45, nameof(Angle));
        TacticValue.Range(SwitchMin, .3, 1.5, nameof(SwitchMin));
        TacticValue.Range(SwitchMax, .3, 2, nameof(SwitchMax));
        if (SwitchMax < SwitchMin)
        {
            throw new ArgumentException("Switch maximum must be at least the minimum.");
        }
        TacticValue.Range(Pitch, 10, 65, nameof(Pitch));
        TacticValue.Range(Distance, 10, 150, nameof(Distance));
        TacticValue.Range(SwitchJumpChance, 0, 100, nameof(SwitchJumpChance));
        TacticValue.Range(LandingJumpChance, 0, 100, nameof(LandingJumpChance));
        TacticValue.Range(JumpMinSpeed, 3, 6, nameof(JumpMinSpeed));
        TacticValue.Range(Refresh, .05, .2, nameof(Refresh));
    }
}

public sealed class RetreatWeaveFrame
{
    public double Now;
    public double VisionAge = 1000;
    public double FireAge = 1000;
    public double Distance;
    public double RearAngle;
    public double Speed;
    public double ForwardDot;
    public double GoalDistance;
    public double GoalHeight;
    public double GeometryAge = 1000;
    public double ObservedYaw;
    public double ObservedPitch;
    public string Action = "";
    public string Target = "";
    public string Context = "";
    public string Source = "";
    public string Block = "";
    public ContactPoint Position;
    public ContactPoint Known;
    public ContactPoint Goal;
    public bool Sprinting;
    public bool Grounded = true;
    public bool CanJump;
    public bool Left;
    public bool Right;
    public bool Straight;
    public bool JumpSafe;
    public bool LandingSafe;
    public bool AtCover;
}

public sealed class RetreatWeaveTrace
{
    public string State = "native";
    public string Reason = "";
    public string Action = "";
    public string Target = "";
    public string Context = "";
    public string Source = "";
    public string Jump = "";
    public string JumpOutcome = "none";

    // X/Y/Z remain the destination for existing replay readers.
    public double SampleTime;
    public double BotX;
    public double BotY;
    public double BotZ;
    public double LateralMeters;
    public int ObservedSwitches;
    public double ValidFor;
    public double Yaw;
    public double Pitch;
    public double Speed;
    public double ObservedYaw;
    public double ObservedPitch;
    public double ContactAge;
    public double GoalDistance;
    public double KnownX;
    public double KnownY;
    public double KnownZ;
    public double X;
    public double Y;
    public double Z;
    public int Switches;
    public int JumpRequests;
    public int AcceptedJumps;
    public int Takeoffs;
    public int Landings;
    public bool MoveRequested;
    public bool GazeRequested;
    public bool Grounded;
    public bool LandingRollSpent;
    public string[] Alternatives = Array.Empty<string>();
}

// R_F's alternating sprint weave and two jump opportunities, using frozen personal evidence.
// Interruptions do not reset the landing roll for the same cover. Actual takeoff is not inferred from acceptance.
public sealed class RetreatWeavePolicy
{
    private ContactPoint routeAnchor;
    private RetreatMotion motion;

    public bool Fresh(double now)
    {
        return Trace != null && Trace.State != "ended" && now >= last && now - last <= (Trace.ValidFor > 0 ? Trace.ValidFor : .25);
    }

    // Check the previous steering request against the next measured position.
    // Turning the camera or rotating the desired heading is not a displacement.
    internal bool ObserveMovement(ContactPoint forward)
    {
        if (Trace == null || !Active || !Trace.MoveRequested || Trace.Yaw == 0)
        {
            motion = default;
            return false;
        }
        bool changed = motion.Record(last, new(Trace.BotX, Trace.BotY, Trace.BotZ), forward, Math.Sign(Trace.Yaw), out double lateral);
        Trace.LateralMeters = lateral;
        if (changed)
        {
            observedSwitches++;
        }
        Trace.ObservedSwitches = observedSwitches;
        return changed;
    }

    private int observedSwitches;
    private string routeTarget = "";
    private string routeKey = "";
    private int routeNumber;

    public string RouteContext(string target, ContactPoint destination)
    {
        var shift = destination - routeAnchor;
        if (routeKey.Length == 0 || target != routeTarget || shift.Dot(shift) > 4)
        {
            routeAnchor = destination;
            routeTarget = target;
            routeKey = (++routeNumber).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        return routeKey;
    }

    public bool Active { get; private set; }
    public RetreatWeaveTrace? Trace { get; private set; }
    private string context = "";
    private string target = "";
    private double nextSwitch;
    private double last = -1;
    private double lastSprint = -1000;
    private double headUntil;
    private double straightUntil;
    private double pendingUntil;
    private double acceptedAt = -1000;
    private double progressAt;
    private double bestDistance;
    private static readonly string[] Choices =
    {
        "Zigzag: clear side on the native escape route",
        "Straight sprint: obstacle, flight or no fresh clearance",
        "Jump: forward speed, native permission and verified landing",
        "SAIN: firing, changed action, stop or no progress",
    };
    private int sign = 1;
    private int switches;
    private int requests;
    private int accepted;
    private int takeoffs;
    private int landings;
    private bool landingSpent;
    private bool awaitingTakeoff;
    private bool airborne;
    private bool stuck;
    private string outcome = "none";

    public static string Gate(RetreatWeaveFrame f, RetreatWeaveConfig c)
    {
        if (!c.Enabled || !c.Weave && !c.HeadDown && !c.Jumps)
        {
            return "weave-disabled";
        }
        if (f.Block.Length > 0)
        {
            return f.Block;
        }
        if (f.Target.Length == 0 || f.Context.Length == 0)
        {
            return "weave-no-personal-threat";
        }
        if (!CornerChase.Point(f.Position) || !CornerChase.Point(f.Known) || !CornerChase.Point(f.Goal))
        {
            return "weave-invalid-position";
        }
        if (
            !Nonnegative(f.Now)
            || !Nonnegative(f.VisionAge)
            || !Nonnegative(f.FireAge)
            || !Nonnegative(f.Distance)
            || !Nonnegative(f.RearAngle)
            || !Nonnegative(f.Speed)
            || !Nonnegative(f.GoalDistance)
            || !Nonnegative(f.GoalHeight)
            || !Nonnegative(f.GeometryAge)
        )
        {
            return "weave-invalid-evidence";
        }
        if (
            !TacticValue.Finite(f.ForwardDot)
            || Math.Abs(f.ForwardDot) > 1
            || !TacticValue.Finite(f.ObservedYaw)
            || !TacticValue.Finite(f.ObservedPitch)
        )
        {
            return "weave-invalid-motion";
        }
        if (f.Distance > c.Distance)
        {
            return "weave-threat-too-far";
        }
        if (f.AtCover || f.GoalDistance < 1.1)
        {
            return "weave-cover-reached";
        }
        if (f.Action != "SeekCover" && f.Action != "Retreat" && f.Action != "RunAway")
        {
            return "weave-native-action-priority";
        }
        return "";
    }

    public bool Tick(RetreatWeaveFrame f, RetreatWeaveConfig c, Func<double> random)
    {
        if (context != f.Context || target != f.Target)
        {
            End("weave-new-context");
            context = f.Context;
            target = f.Target;
            landingSpent = stuck = false;
            observedSwitches = switches = requests = accepted = takeoffs = landings = 0;
            awaitingTakeoff = airborne = false;
            outcome = "none";
            straightUntil = pendingUntil = 0;
        }
        ObserveFlight(f.Grounded, f.Now);
        string reason = Gate(f, c);
        if (reason.Length == 0 && f.Now < last)
        {
            reason = "weave-clock-reset";
        }
        bool was = Active;
        Active = false;
        if (f.Sprinting)
        {
            lastSprint = f.Now;
        }
        bool running = f.Sprinting || was && f.Now - lastSprint < .3 && f.Speed > 2.5;
        if (reason.Length == 0 && !running)
        {
            reason = "weave-not-running";
        }
        if (reason.Length == 0 && (was ? Math.Min(f.VisionAge, f.FireAge) >= 10 : f.VisionAge >= 2 && f.FireAge >= 3))
        {
            reason = "weave-threat-memory-expired";
        }
        if (reason.Length == 0 && f.RearAngle <= 90 && !(was && f.Now < headUntil && f.RearAngle > 80))
        {
            reason = "weave-threat-no-longer-behind";
        }
        double yaw = 0;
        double pitch = 0;
        string jump = "";
        if (reason.Length == 0)
        {
            if (!was)
            {
                sign = random() < .5 ? -1 : 1;
                nextSwitch = f.Now + Interval(c, random);
                headUntil = f.Now + .8;
                progressAt = f.Now;
                bestDistance = f.GoalDistance;
            }
            {
                Active = true;
                reason = "weave-running-from-known-threat";
                pitch = c.HeadDown ? c.Pitch : 0;
                bool fresh = f.GeometryAge <= c.Refresh + .05;
                bool fast = f.Speed >= c.JumpMinSpeed && f.ForwardDot > .85;
                bool canJump = c.Jumps && fresh && fast && f.CanJump && f.Grounded && !awaitingTakeoff && f.Now >= straightUntil;
                if (
                    canJump
                    && !landingSpent
                    && f.GoalDistance >= 3
                    && f.GoalDistance <= 5
                    && f.GoalHeight <= .4
                    && f.LandingSafe
                    && f.JumpSafe
                    && f.GoalDistance <= Math.Max(3, Math.Min(5, f.Speed * .7))
                )
                {
                    landingSpent = true;
                    if (random() * 100 < c.LandingJumpChance)
                    {
                        jump = "landing";
                    }
                }
                if (jump.Length == 0 && f.Grounded && f.Now >= straightUntil && !awaitingTakeoff)
                {
                    if (f.Now >= nextSwitch)
                    {
                        sign = -sign;
                        switches++;
                        nextSwitch = f.Now + Interval(c, random);
                        if (c.Jumps && random() * 100 < c.SwitchJumpChance)
                        {
                            pendingUntil = f.Now + .5;
                        }
                    }
                    if (f.GoalDistance < 6)
                    {
                        pendingUntil = 0;
                    }
                    if (f.Now < pendingUntil && canJump && f.JumpSafe)
                    {
                        jump = "switch";
                        pendingUntil = 0;
                    }
                    if (jump.Length == 0 && c.Weave && fresh)
                    {
                        bool clear = sign < 0 ? f.Left : f.Right;
                        bool other = sign < 0 ? f.Right : f.Left;
                        if (!clear && other)
                        {
                            sign = -sign;
                            nextSwitch = f.Now + Interval(c, random);
                            clear = true;
                        }
                        if (clear)
                        {
                            yaw = sign * c.Angle;
                        }
                        else
                        {
                            reason = "weave-blocked-use-native-route";
                        }
                    }
                }

                if (jump.Length > 0)
                {
                    requests++;
                    straightUntil = f.Now + .8;
                    pendingUntil = 0;
                    yaw = 0;
                }
            }
        }
        if (!Active)
        {
            yaw = pitch = 0;
            jump = "";
            pendingUntil = 0;
        }
        if (!Active)
        {
            motion = default;
        }
        last = f.Now;
        // Tick runs every frame, so the trace is reused
        var trace = Trace ??= new();
        trace.SampleTime = Safe(f.Now);
        trace.BotX = Safe(f.Position.X);
        trace.BotY = Safe(f.Position.Y);
        trace.BotZ = Safe(f.Position.Z);
        trace.ObservedSwitches = observedSwitches;
        trace.State = Active ? "ready" : "native";
        trace.Reason = reason;
        trace.Action = f.Action;
        trace.Target = f.Target;
        trace.Context = f.Context;
        trace.Source = f.Source;
        trace.Yaw = yaw;
        trace.Pitch = pitch;
        trace.Jump = jump;
        trace.JumpOutcome = outcome;
        trace.Speed = Safe(f.Speed);
        trace.ObservedYaw = Safe(f.ObservedYaw);
        trace.ObservedPitch = Safe(f.ObservedPitch);
        trace.ContactAge = Safe(Math.Min(f.VisionAge, f.FireAge));
        trace.GoalDistance = Safe(f.GoalDistance);
        trace.Grounded = f.Grounded;
        trace.LandingRollSpent = landingSpent;
        trace.Switches = switches;
        trace.JumpRequests = requests;
        trace.AcceptedJumps = accepted;
        trace.Takeoffs = takeoffs;
        trace.Landings = landings;
        trace.KnownX = Safe(f.Known.X);
        trace.KnownY = Safe(f.Known.Y);
        trace.KnownZ = Safe(f.Known.Z);
        trace.X = Safe(f.Goal.X);
        trace.Y = Safe(f.Goal.Y);
        trace.Z = Safe(f.Goal.Z);
        trace.Alternatives = Choices;
        trace.MoveRequested = trace.GazeRequested = false;
        trace.LateralMeters = trace.ValidFor = 0;
        return Active;
    }

    public bool ObserveFlight(bool grounded, double now)
    {
        bool changed = false;
        if (awaitingTakeoff && !grounded)
        {
            awaitingTakeoff = false;
            airborne = true;
            takeoffs++;
            outcome = "airborne-observed";
            changed = true;
        }
        if (airborne && grounded)
        {
            airborne = false;
            landings++;
            outcome = "landing-observed";
            changed = true;
        }
        if (awaitingTakeoff && now - acceptedAt > .5)
        {
            awaitingTakeoff = false;
            outcome = "takeoff-not-observed";
            changed = true;
        }
        if (changed && Trace != null)
        {
            Trace.JumpOutcome = outcome;
            Trace.Takeoffs = takeoffs;
            Trace.Landings = landings;
            Trace.Grounded = grounded;
        }
        return changed;
    }

    public void JumpResult(bool success, double now)
    {
        if (Trace == null)
        {
            return;
        }
        outcome = success ? "accepted-awaiting-takeoff" : "native-refused";
        if (success)
        {
            accepted++;
            awaitingTakeoff = true;
            acceptedAt = now;
        }
        Trace.AcceptedJumps = accepted;
        Trace.JumpOutcome = outcome;
        if (Active)
        {
            Trace.State = Trace.MoveRequested || Trace.GazeRequested || success ? "evading" : "ready";
        }
    }

    public void Requested(bool move, bool gaze, RetreatWeaveConfig c)
    {
        if (Trace == null)
        {
            return;
        }
        Trace.MoveRequested = Active && move;
        Trace.GazeRequested = Active && gaze;
        bool applied = Active && (move || gaze || awaitingTakeoff || airborne);
        Trace.State = Active ? (applied ? "evading" : "ready") : Trace.State;
        Trace.ValidFor = applied ? Math.Min(.25, c.Refresh + .1) : 0;
    }

    public void End(string reason)
    {
        Active = false;
        motion = default;
        pendingUntil = 0;
        if (Trace != null)
        {
            Trace.State = "ended";
            Trace.Reason = reason;
            Trace.ValidFor = Trace.Yaw = Trace.Pitch = 0;
            Trace.MoveRequested = Trace.GazeRequested = false;
            Trace.Jump = "";
        }
    }

    private static double Interval(RetreatWeaveConfig c, Func<double> r)
    {
        return c.SwitchMin + (c.SwitchMax - c.SwitchMin) * r();
    }

    private static bool Nonnegative(double v)
    {
        return TacticValue.Finite(v) && v >= 0;
    }

    private static double Safe(double v)
    {
        return TacticValue.Finite(v) ? v : 0;
    }
}
