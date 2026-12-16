using System;
using System.Collections.Generic;

namespace SAIN.SAINComponent.Classes.Tactics.Contact;

public sealed class CoverFeintConfig
{
    public bool Enabled { get; set; } = true;
    public bool BaitPeek { get; set; } = true;
    public bool MagazineCheck { get; set; } = true;
    public bool Jump { get; set; } = true;
    public double PeekChance { get; set; } = 35;
    public double MagazineChance { get; set; } = 30;
    public double MinDistance { get; set; } = 5;
    public double MaxDistance { get; set; } = 40;
    public double MagazineDistance { get; set; } = 20;
    public double SightLoss { get; set; } = 2;
    public double Memory { get; set; } = 30;
    public double MinStep { get; set; } = .9;
    public double MaxStep { get; set; } = 2;
    public double ExposureMin { get; set; } = .2;
    public double ExposureMax { get; set; } = .35;
    public int Peeks { get; set; } = 2;
    public double HoldMin { get; set; } = 4;
    public double HoldMax { get; set; } = 7;
    public double RetryDelay { get; set; } = 20;

    public void Validate()
    {
        TacticValue.Range(PeekChance, 0, 100, nameof(PeekChance));
        TacticValue.Range(MagazineChance, 0, 100, nameof(MagazineChance));
        TacticValue.Range(MinDistance, 3, 15, nameof(MinDistance));
        TacticValue.Range(MaxDistance, 10, 60, nameof(MaxDistance));
        TacticValue.Range(MagazineDistance, 5, 30, nameof(MagazineDistance));
        TacticValue.Range(SightLoss, 1, 5, nameof(SightLoss));
        TacticValue.Range(Memory, 3, 60, nameof(Memory));
        TacticValue.Range(MinStep, .5, 2, nameof(MinStep));
        TacticValue.Range(MaxStep, 1, 3, nameof(MaxStep));
        TacticValue.Range(ExposureMin, .1, .5, nameof(ExposureMin));
        TacticValue.Range(ExposureMax, .15, .8, nameof(ExposureMax));
        TacticValue.Range(Peeks, 1, 2, nameof(Peeks));
        TacticValue.Range(HoldMin, 1, 8, nameof(HoldMin));
        TacticValue.Range(HoldMax, 2, 10, nameof(HoldMax));
        TacticValue.Range(RetryDelay, 10, 90, nameof(RetryDelay));
        if (
            MaxDistance < MinDistance
            || MagazineDistance < MinDistance
            || MagazineDistance > MaxDistance
            || Memory < SightLoss
            || MaxStep < MinStep
            || ExposureMax < ExposureMin
            || HoldMax < HoldMin
        )
        {
            throw new ArgumentException("Cover feint limits must be ordered.");
        }
    }
}

public sealed class CoverFeintFrame
{
    public double Now;
    public double Age;
    public double SightAge;
    public double Distance;
    public double Fire = -1;
    public double Heard = -1;
    public double Speed;
    public double AmmoRatio;
    public string Target = "";
    public string Key = "";
    public string Block = "";
    public ContactPoint Position;
    public ContactPoint Known;
    public bool MagazineAudible;
    public bool Outdoor;
    public bool Cover;
    public bool Ready;
    public bool Healthy;
    public bool Bold;
    public bool Visible;
    public bool Coming;
    public bool Mates;
    public bool Grounded = true;
    public bool RouteValid = true;
    public bool AtGoal;
    public bool Protected;
    public bool Exposed;
}

public sealed class CoverFeintTrace
{
    public string State = "planning";
    public string Kind = "";
    public string FallbackReason = "";
    public string Reason = "";
    public string Target = "";
    public string Source = "personal-vision";
    public string Action = "Freeze";
    public string LastMoveLeg = "";
    public string SoundEvent = "";
    public int Episode;
    public int CompletedPeeks;
    public int MoveRequests;
    public int JumpRequests;
    public int JumpsAccepted;
    public int SoundEvents;
    public int PlaybackSubmissions;
    public int SafetyDeferrals;
    public int ExposureChecks;
    public int PauseChecks;
    public double ValidFor;
    public double Elapsed;
    public double ContactAge;
    public double PeekChance;
    public double MagazineChance;
    public double PeekRoll;
    public double MagazineRoll;
    public double OrderRoll;
    public double PeekWeight;
    public double MagazineWeight;
    public double Exposure;
    public double Hold;
    public double SharedCooldownUntil;
    public double Pause;
    public double Speed;
    public double DistanceMoved;
    public double X;
    public double Y;
    public double Z;
    public double KnownX;
    public double KnownY;
    public double KnownZ;
    public double GoalX;
    public double GoalY;
    public double GoalZ;
    public bool Requested;
    public bool Accepted;
    public bool MovementObserved;
    public bool ExposedObserved;
    public bool ReturnedObserved;
    public bool MagazineRequested;
    public bool PeekPointSelected;
    public bool RecentShotAtMe;
    public bool SquadmateEngaging;
    public bool HeardApproach;
    public bool MagazineAccepted;
    public bool AnimationObserved;
    public bool WeaponReady;
    public bool DrewFire;
    public bool ApproachObserved;
    public bool PauseThresholdPassed;
    public ContactPoint? FirstPeekPoint;
    public ContactPoint? MagazineVisiblePathPoint;
    public ContactPoint? LastExposedPosition;
    public ContactPoint? LastReturnPosition;
    public double LastExposedAt;
    public double LastReturnAt;
    public bool JumpedOut;
    public bool JumpedBack;
    public bool? FirstPeekCrouched;
    public bool? UsedOppositePoint;
    public float? AppliedPeekPose;
    public float PullBackFrom;
    public float PullBackUntil;
    public bool PullBackRequested;
    public string[] Alternatives = Array.Empty<string>();
}

public sealed class CoverFeintPolicy
{
    private readonly RepositionCooldown _cooldown;

    private readonly Func<float, float, float>? _phaseRange;

    public CoverFeintPolicy()
        : this(new RepositionCooldown()) { }

    public CoverFeintPolicy(RepositionCooldown cooldown)
        : this(cooldown, null) { }

    public CoverFeintPolicy(RepositionCooldown cooldown, Func<float, float, float>? phaseRange)
    {
        _cooldown = cooldown;
        _phaseRange = phaseRange;
    }

    private float PhaseThreshold(float min, float max)
    {
        return _phaseRange != null ? _phaseRange(min, max) : min + (max - min) * (float)_unitRoll();
    }

    public readonly PreparationWait Preparation = new();

    private sealed class History
    {
        public double At;
        public double Fire;
        public double Heard;
        public ContactPoint Known;
    }

    private double _nextRoll;
    private double _returnDeadline;
    private bool _exposedThisLeg;
    private float _nextMoveOrder;
    private bool _alternatePending;
    private Func<double> _unitRoll = null!;
    private int _episode;
    private double _started;
    private double _phaseAt;
    private double _lastTime;
    private double _fireAt;
    private double _heardAt;
    public CoverFeintTrace? Trace { get; private set; }
    public ContactPoint Home;
    public ContactPoint Known;
    public ContactPoint Goal;

    public ContactPoint LookPoint
    {
        get { return Trace is { Kind: "magazine", MagazineVisiblePathPoint: { } point } ? point : Known; }
    }

    public bool Active
    {
        get { return Trace != null && Trace.State != "ended"; }
    }

    public bool Moving
    {
        get { return Trace?.State is "out" or "back"; }
    }

    public bool WantsRoute
    {
        get { return Trace?.State is "out-pending" or "back-pending"; }
    }

    private bool Returning
    {
        get { return Trace?.State is "back" or "back-pending"; }
    }

    internal float NativeArrivalDistance
    {
        get { return .15f; }
    }

    internal bool AtHorizontalGoal(float distanceSquared, bool protectedHere)
    {
        return distanceSquared < .49f && (Returning ? protectedHere : !protectedHere);
    }

    public bool SprintPeekLeg
    {
        get { return Trace is { CompletedPeeks: 0 } && (Moving || WantsRoute); }
    }

    internal const int PeekCandidates = 16;

    internal static (float Lateral, float Forward) PeekOffset(int index, int firstSide)
    {
        float distance = (index % 4) switch
        {
            0 => 1.1f,
            1 => 1.5f,
            2 => .9f,
            _ => 2f,
        };
        return (distance * (index < 8 ? firstSide : -firstSide), index % 8 < 4 ? 0f : .6f * distance);
    }

    public ContactPoint? OppositePeekProbe
    {
        get { return Trace is { State: "pause", UsedOppositePoint: null, FirstPeekPoint: { } first } ? Home + (Home - first) : null; }
    }

    public float? TargetPeekPose
    {
        get
        {
            return Trace switch
            {
                { State: "out" or "out-pending", FirstPeekCrouched: bool low, CompletedPeeks: var count } => (count == 0 ? low : !low)
                    ? .55f
                    : 1f,
                { Kind: "magazine", State: "hold" } => .8f,
                { State: "final-hold" } => 1f,
                _ => null,
            };
        }
    }

    internal static bool StillOwnsLoweredPose(float applied, float current)
    {
        return applied < 1f && Math.Abs(current - applied) < .01f;
    }

    public int HistoryCount
    {
        get { return 0; }
    }

    public static string Gate(CoverFeintFrame f, CoverFeintConfig c)
    {
        if (!c.Enabled)
        {
            return "feint-disabled";
        }
        if (f.Block.Length > 0)
        {
            return f.Block;
        }
        if (
            !OutdoorRelocation.Valid(f.Now)
            || !OutdoorRelocation.Valid(f.Age)
            || !OutdoorRelocation.Valid(f.SightAge)
            || !OutdoorRelocation.Valid(f.Speed)
            || !OutdoorRelocation.Valid(f.Distance)
            || !TacticValue.Finite(f.Fire)
            || !TacticValue.Finite(f.Heard)
            || !TacticValue.Finite(f.AmmoRatio)
            || f.AmmoRatio < 0
            || !f.Position.Finite
            || !f.Known.Finite
            || f.Target.Length == 0
            || f.Key.Length == 0
        )
        {
            return "feint-invalid-context";
        }
        if (
            !f.Cover
            || f.Visible
            || f.SightAge < c.SightLoss
            || f.SightAge > c.Memory
            || f.Distance < c.MinDistance
            || f.Distance > c.MaxDistance
        )
        {
            return "feint-wait-for-covered-known-contact";
        }
        return "";
    }

    public static bool MateEngaging(string target, string mateTarget, bool visible, double sightAge)
    {
        return mateTarget == target && (visible || sightAge < 5);
    }

    private static bool CanPeek(CoverFeintFrame f, CoverFeintConfig c)
    {
        return c.BaitPeek && f.Bold && f.Grounded && f.Protected;
    }

    private static bool CanCheckMagazine(CoverFeintFrame f, CoverFeintConfig c)
    {
        return c.MagazineCheck && f.AmmoRatio >= .5;
    }

    public bool Begin(CoverFeintFrame f, CoverFeintConfig c, Func<double> random)
    {
        if (Active || f.Now < _cooldown.Until || Gate(f, c).Length > 0)
        {
            return false;
        }
        if (f.Now < _nextRoll)
        {
            return false;
        }
        bool peek = CanPeek(f, c);
        bool mag = CanCheckMagazine(f, c);
        if (!peek && !mag)
        {
            return false;
        }
        _nextRoll = f.Now + c.RetryDelay;
        double order = random();
        double pr = random();
        double mr = random();
        double hold = random();
        foreach (double v in new[] { order, pr, mr, hold })
        {
            if (!TacticValue.Finite(v) || v < 0 || v >= 1)
            {
                return false;
            }
        }
        bool recentShotAtMe = f.Fire > 0 && f.Now - f.Fire < 10;
        double pw = (1 + (recentShotAtMe ? 1 : 0)) * (f.Healthy ? 1 : .4) + (f.Mates ? .7 : 0);
        double mw = (1 + (f.Coming ? 1.5 : 0) + (f.Distance < 20 ? .5 : 0)) * (f.Distance > 30 ? .4 : 1);
        bool peekFirst = order * (pw + mw) < pw;
        bool p = peek && pr * 100 < c.PeekChance;
        bool m = mag && mr * 100 < c.MagazineChance;
        string kind = peekFirst
            ? (
                p ? "peek"
                : m ? "magazine"
                : ""
            )
            : (
                m ? "magazine"
                : p ? "peek"
                : ""
            );
        _alternatePending = kind == (peekFirst ? "peek" : "magazine");
        _unitRoll = random;
        Preparation.Clear();
        Home = Goal = f.Position;
        Known = f.Known;
        _started = _phaseAt = _lastTime = f.Now;
        _fireAt = f.Fire;
        _heardAt = f.Heard;
        Trace = new()
        {
            Episode = ++_episode,
            Kind = kind,
            Target = f.Target,
            Requested = kind.Length > 0,
            PeekChance = c.PeekChance,
            MagazineChance = c.MagazineChance,
            PeekRoll = pr * 100,
            MagazineRoll = mr * 100,
            OrderRoll = order * 100,
            PeekWeight = pw,
            MagazineWeight = mw,
            RecentShotAtMe = recentShotAtMe,
            SquadmateEngaging = f.Mates,
            HeardApproach = f.Coming,
            Hold = c.HoldMin + hold * (c.HoldMax - c.HoldMin),
            ContactAge = f.Age,
            WeaponReady = f.Ready,
            KnownX = Known.X,
            KnownY = Known.Y,
            KnownZ = Known.Z,
            ValidFor = .3,
            Alternatives = new[]
            {
                peek ? "Bait peek: eligible" : "Bait peek: disabled or personality/health unsuitable",
                mag ? "Magazine check: eligible" : "Magazine check: unavailable or too far",
                "Stay in cover; no forced opponent reaction",
            },
        };
        if (kind.Length == 0)
        {
            End("feint-chose-to-stay");
            return false;
        }
        Set("planning", "feint-selected", f.Now);
        return true;
    }

    public void Accepted(bool accepted)
    {
        Accepted(accepted, _lastTime);
    }

    public void Accepted(bool accepted, double now)
    {
        Accepted(accepted, now, false);
    }

    public void Accepted(bool accepted, double now, bool standAndShoot)
    {
        if (!Active)
        {
            return;
        }
        if (!accepted && standAndShoot && Trace!.PeekPointSelected)
        {
            EndOnSight("feint-stand-and-shoot", now);
            return;
        }
        Trace!.Accepted = accepted;
        if (!accepted)
        {
            End("feint-native-priority", now);
        }
    }

    public void DeferSafety(CoverFeintFrame f, CoverFeintConfig c, double lastSafety)
    {
        if (!Active)
        {
            return;
        }
        Trace!.SafetyDeferrals++;
        if (!TacticValue.Finite(f.Now) || f.Now < _started || !TacticValue.Finite(lastSafety))
        {
            End("feint-invalid-safety-clock");
            return;
        }
        Trace.Reason = "feint-waiting-for-safety-budget";
    }

    public void Alternative(string why)
    {
        if (Trace == null)
        {
            return;
        }
        var a = new List<string>(Trace.Alternatives);
        if (a.Count == 8)
        {
            a.RemoveAt(0);
        }
        a.Add(why);
        Trace.Alternatives = a.ToArray();
    }

    public bool Plan(ContactPoint goal, double now)
    {
        if (!Active || Trace!.State != "planning" || !goal.Finite)
        {
            return false;
        }
        SetGoal(goal);
        _exposedThisLeg = false;
        Trace.PeekPointSelected = Trace.Kind == "peek";
        if (Trace.PeekPointSelected)
        {
            Trace.FirstPeekPoint = goal;
            Trace.FirstPeekCrouched = _unitRoll() < .4;
            _alternatePending = false;
        }
        Set(Trace.Kind == "peek" ? "out-pending" : "mag-pending", "feint-plan-ready", now);
        return true;
    }

    public void ResolveOppositePeek(ContactPoint? sampled, double now)
    {
        if (Trace is not { State: "pause", UsedOppositePoint: null, FirstPeekPoint: { } first } t)
        {
            return;
        }
        t.UsedOppositePoint = sampled.HasValue;
        SetGoal(sampled ?? first);
        AdvancePeekPause(now);
    }

    private void AdvancePeekPause(double now)
    {
        if (Trace is { State: "pause", PauseThresholdPassed: true, UsedOppositePoint: bool opposite })
        {
            _exposedThisLeg = false;
            Set("out-pending", opposite ? "feint-opposite-side" : "feint-reuse-opening", now);
        }
    }

    private void SetGoal(ContactPoint goal)
    {
        Goal = goal;
        Trace!.GoalX = goal.X;
        Trace.GoalY = goal.Y;
        Trace.GoalZ = goal.Z;
    }

    public bool MoveOrderDue(double now)
    {
        return WantsRoute || (Moving && (float)now > _nextMoveOrder);
    }

    public bool WaitingForReturnLanding(CoverFeintFrame frame)
    {
        return Trace is { State: "back-pending", JumpedOut: true } && !frame.Grounded;
    }

    public void MoveResult(double now, bool accepted)
    {
        if (!MoveOrderDue(now))
        {
            return;
        }
        var t = Trace!;
        t.MoveRequests++;
        t.LastMoveLeg = t.State is "out-pending" or "out" ? "out" : "back";
        if (!accepted)
        {
            End("feint-no-path", now);
            return;
        }
        _nextMoveOrder = (float)now + .6f;
        if (t.State == "back-pending")
        {
            // Landing and path acquisition precede the walk home. Renewals share this deadline.
            _returnDeadline = now + Math.Max(1.2, Math.Min(3, .6 + t.DistanceMoved));
        }
        // A renewed order belongs to the same leg and keeps its original phase clock.
        t.State = t.LastMoveLeg;
        t.Reason = "feint-native-move-requested";
    }

    public void NoPeekPoint(CoverFeintFrame f, CoverFeintConfig c)
    {
        if (Trace is { Kind: "peek", State: "planning" })
        {
            PreparationFailed("feint-no-peek-point", f, c);
        }
    }

    public void NoFirearm(CoverFeintFrame f, CoverFeintConfig c)
    {
        if (Trace?.State == "mag-pending")
        {
            PreparationFailed("feint-no-firearm", f, c);
        }
    }

    private void PreparationFailed(string why, CoverFeintFrame f, CoverFeintConfig c)
    {
        var t = Trace!;
        End(why, f.Now);
        if (!_alternatePending)
        {
            return;
        }
        _alternatePending = false;
        bool tryMagazine = t.Kind == "peek";
        if (tryMagazine ? !CanCheckMagazine(f, c) || t.MagazineRoll >= c.MagazineChance : !CanPeek(f, c) || t.PeekRoll >= c.PeekChance)
        {
            return;
        }

        // Continue the original ordered choice. A refused native check has already started its cooldown.
        t.Kind = tryMagazine ? "magazine" : "peek";
        t.FallbackReason = why;
        Alternative(why + " -> " + t.Kind);
        Home = Goal = f.Position;
        Set("planning", "feint-trying-alternate", f.Now);
    }

    public void RequestMagazineCheck(ContactPoint? visiblePathPoint)
    {
        if (Trace is { State: "mag-pending", MagazineRequested: false } t)
        {
            t.MagazineVisiblePathPoint = visiblePathPoint;
            t.MagazineRequested = true;
        }
    }

    public void MagazineResult(bool accepted, bool operation, CoverFeintFrame f, CoverFeintConfig c)
    {
        if (Trace?.State != "mag-pending")
        {
            return;
        }
        Trace.MagazineRequested = true;
        Trace.MagazineAccepted = accepted;
        Trace.AnimationObserved = accepted && operation;
        if (!accepted)
        {
            PreparationFailed("feint-magazine-refused", f, c);
            return;
        }
        _alternatePending = false;
        Set("mag-check", "feint-waiting-for-actual-animation", f.Now);
    }

    public void MagazineObserved(bool operation, bool ready, double now)
    {
        if (Trace?.State != "mag-check")
        {
            return;
        }
        Trace.AnimationObserved |= operation;
        Trace.WeaponReady = ready;
        if (now - _phaseAt >= 1.8)
        {
            Set("hold", "feint-hold-approach", now);
        }
    }

    public void Sound(string name, bool playback)
    {
        if (!Active || Trace!.Kind != "magazine" || Trace.State != "mag-check")
        {
            return;
        }
        if (playback)
        {
            Trace.PlaybackSubmissions++;
        }
        else
        {
            Trace.SoundEvents++;
            Trace.SoundEvent = name;
        }
    }

    public string? PeekJumpKind(double now, CoverFeintConfig config)
    {
        if (!config.Jump || !SprintPeekLeg)
        {
            return null;
        }
        return Trace switch
        {
            { State: "out" or "out-pending", JumpedOut: false } => "bait-out",
            { State: "back" or "back-pending", JumpedBack: false } when (float)now - (float)_phaseAt > .05f => "bait-back",
            _ => null,
        };
    }

    public void JumpResult(bool accepted)
    {
        if (!SprintPeekLeg)
        {
            return;
        }
        var t = Trace!;
        bool outward = t.State is "out" or "out-pending";
        if (outward ? t.JumpedOut : t.JumpedBack)
        {
            return;
        }
        t.JumpRequests++;
        if (!accepted)
        {
            return;
        }
        if (outward)
        {
            t.JumpedOut = true;
        }
        else
        {
            t.JumpedBack = true;
        }
        t.JumpsAccepted++;
    }

    public bool Observe(CoverFeintFrame f, CoverFeintConfig c)
    {
        return Observe(f, c, actionTick: true);
    }

    public bool Observe(CoverFeintFrame f, CoverFeintConfig c, bool actionTick)
    {
        if (!Active)
        {
            return false;
        }
        var t = Trace!;
        _lastTime = f.Now;
        t.Elapsed = f.Now - _started;
        t.ContactAge = f.Age;
        t.X = f.Position.X;
        t.Y = f.Position.Y;
        t.Z = f.Position.Z;
        t.Speed = f.Speed;
        t.DistanceMoved = (f.Position - Home).Length;
        t.WeaponReady = f.Ready;
        if (f.Block.Length > 0 || !c.Enabled || f.Target != t.Target || t.Elapsed >= 30)
        {
            End(f.Block.Length > 0 ? f.Block : "feint-session-ended");
            return false;
        }
        if (f.Visible)
        {
            EndOnSight("feint-enemy-spotted", f.Now);
            return false;
        }
        t.DrewFire |= f.Fire > _fireAt + .01;
        t.ApproachObserved |= f.Coming && f.Heard > _heardAt + .01;
        if (t.Kind == "magazine")
        {
            if (t.State == "hold" && f.Now - _phaseAt >= t.Hold)
            {
                End("feint-hold-finished");
            }
            return Active;
        }
        if (Moving || WantsRoute)
        {
            t.MovementObserved |= t.DistanceMoved > .15;
            if (actionTick)
            {
                AdvanceMove(f, c);
            }
        }
        else if (actionTick && t.State == "show")
        {
            t.Exposure = PhaseThreshold((float)c.ExposureMin, (float)c.ExposureMax);
            t.ExposureChecks++;
            if ((float)f.Now - (float)_phaseAt > t.Exposure)
            {
                Return(f.Now, "feint-short-exposure-complete");
            }
        }
        else if (actionTick && t.State == "pause" && !t.PauseThresholdPassed)
        {
            t.Pause = PhaseThreshold(.8f, 2.2f);
            t.PauseChecks++;
            if ((float)f.Now - (float)_phaseAt > t.Pause)
            {
                // The geometry check may be budgeted for a later update.
                t.PauseThresholdPassed = true;
                AdvancePeekPause(f.Now);
            }
        }
        if (t.State == "final-hold" && f.Now - _phaseAt >= 2.5)
        {
            End("feint-hold-finished");
        }
        return Active;
    }

    private void Return(double now, string why)
    {
        SetGoal(Home);
        _returnDeadline = now + 1.2;
        Set("back-pending", why, now);
    }

    public void AdvanceMove(CoverFeintFrame f, CoverFeintConfig c)
    {
        if (Trace is { State: "back" or "back-pending" } back)
        {
            if (f.AtGoal && f.Grounded && f.Protected)
            {
                if (!_exposedThisLeg)
                {
                    End("feint-opening-occluded", f.Now);
                    return;
                }
                back.LastReturnPosition = f.Position;
                back.LastReturnAt = f.Now;
                back.ReturnedObserved = true;
                back.CompletedPeeks++;
                Set(back.CompletedPeeks >= c.Peeks ? "final-hold" : "pause", "feint-peek-complete", f.Now);
            }
            else if (f.Now > _returnDeadline)
            {
                End("feint-return-timeout", f.Now);
            }
            return;
        }
        if (Trace is not { State: "out" or "out-pending" } outward)
        {
            return;
        }
        var offset = f.Position - Home;
        if (f.Exposed && offset.X * offset.X + offset.Z * offset.Z > .15 * .15)
        {
            outward.LastExposedPosition = f.Position;
            outward.LastExposedAt = f.Now;
            outward.LastReturnPosition = null;
            _exposedThisLeg = outward.ExposedObserved = true;
            Set("show", "feint-show-shoulder", f.Now);
        }
        else if (f.Now - _phaseAt > 3)
        {
            // A sampled opening can stay occluded at the bot's actual stance height.
            Return(f.Now, "feint-opening-occluded");
        }
    }

    private void Set(string state, string reason, double now)
    {
        Trace!.State = state;
        Trace.Reason = reason;
        _phaseAt = now;
        Trace.ValidFor = .3;
    }

    public void End(string why)
    {
        End(why, _lastTime);
    }

    private void EndOnSight(string why, double now)
    {
        if (Trace is { Kind: "peek", PeekPointSelected: true } t)
        {
            t.PullBackFrom = (float)now + .9f;
            t.PullBackUntil = t.PullBackFrom + 1.6f;
        }
        End(why, now);
    }

    public bool ShouldPullBack(double now)
    {
        return Trace is { PullBackUntil: > 0 } t && now >= t.PullBackFrom && now < t.PullBackUntil;
    }

    public void End(string why, double now)
    {
        if (Trace == null)
        {
            return;
        }
        if (Active && (Trace.PeekPointSelected || (Trace.Kind == "magazine" && Trace.MagazineRequested)))
        {
            Trace.SharedCooldownUntil = _cooldown.AfterSession(now);
        }
        Trace.State = "ended";
        Trace.Reason = why;
        Trace.ValidFor = 0;
    }

    public void Clear(string why)
    {
        Clear(why, _lastTime);
    }

    public void Clear(string why, double now)
    {
        Clear(why, now, false);
    }

    public void Clear(string why, double now, bool preservePullBack)
    {
        if (Active)
        {
            End(why, now);
        }
        if (!preservePullBack && Trace != null)
        {
            Trace.PullBackUntil = Trace.PullBackFrom = 0;
        }
        _nextRoll = 0;
    }
}
