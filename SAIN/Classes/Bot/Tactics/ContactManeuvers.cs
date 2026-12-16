using System;
using EFT;
using EFT.InventoryLogic;
using SAIN.Components;
using SAIN.Helpers;
using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.Classes.Mover;
using SAIN.SAINComponent.Classes.Tactics.Contact;
using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;
using TacticPoint = SAIN.SAINComponent.Classes.Tactics.Contact.ContactPoint;

namespace SAIN.SAINComponent.Classes.Tactics;

// Each action owns only the path and posture that it actually requested.
internal sealed partial class ContactManeuvers(BotComponent bot)
{
    private readonly CombatStep step = new();
    private readonly FirePause pause = new();
    private readonly CornerPeek peek = new();
    private readonly CombatLean lean = new();
    private readonly CornerChase chase = new();
    private readonly CornerPrefire prefire = new();
    private readonly ChaseObservation sight = new();
    private readonly TacticalJumpPolicy jump = new();
    private readonly RetreatWeavePolicy weave = new();
    private readonly AngleWatch watch = new();
    private readonly HoldAngle hold = new();
    private readonly NavMeshPath route = new();
    private NavMeshPath closeRoute;
    private SourcePeekSpot peekSpot;
    private Enemy previousEnemy;
    private float holdSince;
    private float nextPath;
    private float nextLean;
    private float nextChase;
    private float nextWatch;
    private float nextStepAttempt;
    private Vector3 chaseAim;
    private LeanSetting appliedLean;
    private int observedStep = -1;
    private int observedLean = -1;
    private int stepCandidate;
    private float measuredSidesAt = -10;
    private Vector3 measuredSide;
    private Vector3 measuredEye;
    private bool leftClear;
    private bool rightClear;
    private static readonly CombatStepConfig Step = new();
    private static readonly FirePauseConfig Pause = new();
    private static readonly CornerPeekConfig Peek = new();
    private static readonly CombatLeanConfig Lean = new();
    private static readonly CornerChaseConfig Chase = new();
    private static readonly CornerPrefireConfig Prefire = new();
    private static readonly TacticalJumpConfig Jump = new();
    private static readonly RetreatWeaveConfig Weave = new();
    private static readonly AngleWatchConfig Watch = new();
    private static readonly HoldAngleConfig Hold = new();

    internal static void ApplyDifficulty(SAIN.Preset.Shared.GlobalSettings.Categories.General.TacticalDifficultySettings settings)
    {
        Prefire.Chance = settings.PrefireChance;
        Chase.Cooldown = settings.ChaseCooldown;
        foreach (var value in settings.ChaseChance)
        {
            Chase.Chances[value.Key.ToString()] = value.Value;
        }
        Peek.Chance = settings.PeekChance;
        Peek.CooldownMin = settings.PeekCooldownMin;
        Peek.CooldownMax = settings.PeekCooldownMax;
        Lean.Chance = settings.LeanChance;
        Lean.CooldownMin = settings.LeanCooldownMin;
        Lean.CooldownMax = settings.LeanCooldownMax;
        Feint.PeekChance = settings.FeintPeekChance;
        Feint.MagazineChance = settings.FeintMagazineChance;
        Feint.RetryDelay = settings.FeintRetry;
        Relocate.Chance = settings.RelocationChance;
        Relocate.RetryDelay = settings.RelocationRetry;
        Jump.AirShotChance = settings.AirShotChance;
    }

    private readonly CombatStepFrame frame = new();
    private readonly FirePauseFrame fireFrame = new();
    private CombatLeanFrame leanFrame;
    private static readonly Func<double> Draw = () => Random.value;

    private static int Mask
    {
        get { return LayersMaskController.HighPolyWithTerrainMask; }
    }

    private float Now
    {
        get { return Time.time; }
    }

    private bool Ground
    {
        get { return bot.Player.MovementContext.IsGrounded; }
    }

    private float Speed
    {
        get { return Flat(bot.Player.Velocity).magnitude; }
    }

    private float Stamina
    {
        get { return bot.Player.Physical.Stamina.NormalValue * 100; }
    }

    private static Vector3 Flat(Vector3 p)
    {
        return new(p.x, 0, p.z);
    }

    private static TacticPoint P(Vector3 p)
    {
        return new(p.x, p.y, p.z);
    }

    private static Vector3 V(TacticPoint p)
    {
        return new((float)p.X, (float)p.Y, (float)p.Z);
    }

    internal void RecordDiagnostics(TacticalRaidJournal journal)
    {
        if (bot.GoalEnemy?.EnemyProfileId is not string target)
        {
            return;
        }
        if (step.Trace is { } stepTrace && stepTrace.Target == target)
        {
            journal.Detail(bot, "M01", "snapshot", stepTrace, stepTrace.Target);
        }
        if (pause.Trace is { } pauseTrace && pauseTrace.Target == target)
        {
            journal.Detail(bot, "M02", "snapshot", pauseTrace, pauseTrace.Target);
        }
        if (peek.Trace is { } peekTrace && peekTrace.Target == target)
        {
            journal.Detail(bot, "M03", "snapshot", peekTrace, peekTrace.Target);
        }
        if (lean.Trace is { } leanTrace && leanTrace.Target == target)
        {
            journal.Detail(bot, "M04", "snapshot", leanTrace, leanTrace.Target);
        }
        if (chase.Trace is { } chaseTrace && chaseTrace.Target == target)
        {
            journal.Detail(bot, "M05", "snapshot", chaseTrace, chaseTrace.Target);
        }
        if (prefire.Trace is { } prefireTrace && prefireTrace.Target == target)
        {
            journal.Detail(bot, "M06", "snapshot", prefireTrace, prefireTrace.Target);
        }
        if (watch.Trace is { } watchTrace && watchTrace.Target == target)
        {
            journal.Detail(bot, "M07", "snapshot", watchTrace, watchTrace.Target);
        }
        if (hold.Trace is { } holdTrace && holdTrace.Target == target)
        {
            journal.Detail(bot, "M08", "snapshot", holdTrace, holdTrace.Target);
        }
        if (
            weave.Fresh(Now)
            && weave.Trace is { } weaveTrace
            && weaveTrace.Target == target
            && (!weave.Active || bot.Player.IsSprintEnabled && weaveTrace.Action == bot.Decision.CurrentCombatDecision.CachedName())
        )
        {
            journal.Detail(bot, "M11", "snapshot", weaveTrace, weaveTrace.Target);
        }
        if (jump.Trace is { } jumpTrace && jumpTrace.Target == target)
        {
            journal.Detail(bot, "M12", "snapshot", jumpTrace, jumpTrace.Target);
        }
        if (relocation?.Trace is { } relocationTrace && relocationTrace.Target == target)
        {
            journal.Detail(bot, "M13", "snapshot", relocationTrace, relocationTrace.Target);
        }
        if (feint?.Trace is { } feintTrace && feintTrace.Target == target)
        {
            journal.Detail(bot, "M14", "snapshot", feintTrace, feintTrace.Target);
        }
    }

    private void Report(string feature, string stage)
    {
        bot.OnTacticalManeuver(feature, stage);
    }

    private bool HandsFree
    {
        get { return HandsAvailable(false); }
    }

    private bool HandsAvailable(bool ownThrow)
    {
        return bot.Medical?.ProtectPosture != true
            && bot.Player.HandsController is not IMedsController
            && (bot.Player.HandsController?.Item is Weapon || ownThrow)
            && !bot.BotOwner.WeaponManager.Reload.Reloading
            && !bot.BotOwner.WeaponManager.Selector.IsChanging
            && (!bot.BotOwner.WeaponManager.Grenades.ThrowindNow || ownThrow);
    }

    private bool Eligible(Enemy e, bool continuingRelocation = false, bool throwingOwnGrenade = false)
    {
        return e != null
            && !e.IsZombie
            && e.EnemyKnown
            && bot.SAINLayersActive
            && (continuingRelocation || !bot.DoorTactic.Active)
            && !bot.BotOwner.DoorOpener.Interacting
            && HandsAvailable(throwingOwnGrenade)
            && bot.Decision.CurrentSelfDecision == ESelfActionType.None
            && bot.Grenade.GrenadeDangerPoint == null
            && TacticalRoleScope.Supports(bot)
            && TacticalIntegration.Allows(bot);
    }

    private CombatStepFrame Capture(Enemy e, string action)
    {
        var known = e.KnownPlaces.LastSeenPlace;
        frame.Now = Now;
        frame.Position = P(bot.Position);
        frame.Target = e.EnemyProfileId;
        frame.Visible = e.IsVisible;
        frame.Distance = e.RealDistance;
        frame.Known = known == null ? default : P(known.Position);
        frame.ContactAge = e.IsVisible ? 0 : e.TimeSinceSeen;
        frame.Source = known == null ? "" : "personal-vision";
        frame.Action = action;
        frame.Personality = bot.Info.Personality.CachedName();
        frame.Grounded = Ground;
        frame.Sprinting = bot.Player.IsSprintEnabled;
        frame.Ready = HandsFree;
        frame.Immobile = bot.Player.IsInPronePose;
        frame.NativeRouteValid = closeRoute == null || bot.Mover.ActivePath == null || bot.Mover.FindTacticalRoute(closeRoute) != null;
        if (e.IsVisible && known != null)
        {
            sight.Sample(frame.Target, true, frame.Known, Now);
        }
        return frame;
    }

    private bool ClearWalk(Vector3 from, Vector3 proposed, out Vector3 end)
    {
        end = default;
        if (
            !NavMesh.SamplePosition(proposed, out var h, .55f, -1)
            || Mathf.Abs(h.position.y - from.y) > .65f
            || NavMesh.Raycast(from, h.position, out _, -1)
            || !DoorPanelClearance.IsClear(h.position)
            || Physics.Linecast(from + Vector3.up * .6f, h.position + Vector3.up * .6f, Mask)
        )
        {
            return false;
        }
        end = h.position;
        return true;
    }

    private bool Walk(Vector3 end)
    {
        if (!bot.Mover.CanGoToPoint(end, out var path, true) || !bot.Mover.WalkToPointByWay(path, true, .15f, false))
        {
            return false;
        }
        closeRoute = path;
        return true;
    }

    private void StopPath()
    {
        bot.Mover.CancelTacticalRoute(closeRoute);
        closeRoute = null;
    }

    private void SetLean(int side)
    {
        var next =
            side < 0 ? LeanSetting.Left
            : side > 0 ? LeanSetting.Right
            : LeanSetting.None;
        if (next != LeanSetting.None || bot.Mover.Lean.LeanDirection == appliedLean)
        {
            bot.Mover.Lean.FastLean(next);
        }
        appliedLean = next;
    }

    internal bool CloseFight(Enemy e, string action)
    {
        if (!Eligible(e) || !Environment.CombatSteps && !Environment.CombatLeans)
        {
            ResetAction();
            return false;
        }
        var f = Capture(e, action);
        var side = Vector3.Cross(Vector3.up, Flat(V(f.Known) - bot.Position).normalized);
        if (Environment.CombatSteps && !peek.Active && !step.Active && Now >= nextStepAttempt)
        {
            nextStepAttempt = Now + .2f;
            if (step.Begin(f, Step, Draw(), Draw(), Draw()))
            {
                stepCandidate = 0;
                pause.Begin(step.Trace.Episode, f.Target, Now, Draw(), Draw(), Pause);
                bool bold = f.Personality is "Chad" or "GigaChad" or "Wreckless";
                if (Environment.CornerPeeks && peek.Begin(f, step.Trace.Episode, Peek, Draw(), Draw(), Draw(), Draw(), bold))
                {
                    bot.Mover.Stop();
                }
            }
        }
        if (peek.Active && Corner(f, side))
        {
            return true;
        }
        Head(f, side);
        if (!step.Active)
        {
            return false;
        }
        var w = (Weapon)bot.Player.HandsController.Item;
        if (
            step.Trace.MovementObserved
            && step.Trace.Episode != observedStep
            && closeRoute != null
            && bot.Mover.ActivePath is { Moving: true } active
            && ReferenceEquals(active.NavMeshPath, closeRoute)
        )
        {
            observedStep = step.Trace.Episode;
            Report("M01", "displaced on owned route");
        }
        if (!step.Observe(f, Step, pause.Pausing))
        {
            StopPath();
            pause.End("movement-ended");
            return false;
        }
        var pf = fireFrame;
        pf.Now = Now;
        pf.SequenceDeadline = step.Deadline;
        pf.Target = f.Target;
        pf.Action = action;
        pf.Known = f.Known;
        pf.ContactAge = f.ContactAge;
        pf.Distance = f.Distance;
        pf.SinceHit = bot.Medical.TimeSinceShot;
        pf.Speed = Speed;
        pf.CompletedSteps = step.Trace.CompletedSteps;
        pf.Weapon = w.Id.ToString();
        pf.Mode = w.SelectedFireMode is Weapon.EFireMode.single or Weapon.EFireMode.doubleaction ? "single" : "automatic";
        pf.Shooting = bot.BotOwner.ShootData.Shooting;
        pf.CanFire = bot.ManualShoot.CanShoot(checkFF: false);
        pf.RouteFree = bot.Mover.ActivePath == null || bot.Mover.FindTacticalRoute(closeRoute) != null;
        if (pause.Pausing)
        {
            if (!pf.RouteFree)
            {
                pause.End("pause-route-replaced");
                step.End("movement-route-replaced", Now);
                return false;
            }
            bool settled = pause.Trace.StopObserved;
            if (pause.Observe(pf, Pause))
            {
                if (!settled && pause.Trace.StopObserved)
                {
                    Report("M02", "stop observed");
                }
                ApplyFiringPauseInput();
                return true;
            }
            step.ResumeAfterPause(Now);
        }
        if (Environment.FirePauses && pause.TryStart(pf, Pause))
        {
            if (!bot.Mover.TryStopForFiringPause(closeRoute))
            {
                pause.End("pause-route-replaced");
                step.End("movement-route-replaced", Now);
                closeRoute = null;
                return false;
            }
            closeRoute = null;
            pause.ConfirmRequest();
            ApplyFiringPauseInput();
            Report("M02", "stopped");
            return true;
        }
        if (Now >= nextPath && Now >= step.StepDeadline)
        {
            nextPath = Now + .06f;
            int sign = (step.Trace.Requests & 1) == 0 ? 1 : -1;
            var candidate = CombatStep.Candidate(f.Position, step.Anchor, f.Known, stepCandidate, sign, Step.Radius, out var direction);
            if (direction.Length > 0 && ClearWalk(bot.Position, V(candidate), out var goal) && Walk(goal))
            {
                if (step.Request(P(goal), direction, Now, Draw(), Step))
                {
                    stepCandidate = 0;
                    Report("M01", "walk");
                    return true;
                }
                StopPath();
            }
            if (++stepCandidate < 6 && direction.Length > 0)
            {
                return true;
            }
            step.End("movement-no-clear-route", Now);
            return false;
        }
        return true;
    }

    private void ApplyFiringPauseInput()
    {
        bot.Player.Move(Vector2.zero);
        if (Speed <= FirePause.StationarySpeed)
        {
            bot.BotOwner.AimingManager?.CurrentAiming?.Move(0f);
        }
    }

    private bool Corner(CombatStepFrame f, Vector3 side)
    {
        Vector3 known = V(f.Known) + Vector3.up * 1.2f;
        if (peek.Trace.State == "planning" && peek.SettleOrigin(f.Position, Speed, Ground, Now))
        {
            bool found = false;
            foreach (int d in BothSides)
            {
                if (
                    ClearWalk(bot.Position, bot.Position + side * d, out var hide)
                    && Physics.Linecast(hide + Vector3.up * 1.2f, known, Mask)
                    && !Physics.Linecast(bot.Transform.EyePosition, known, Mask)
                    && peek.Plan(P(hide), peek.Trace.RequestedStyle, Now)
                )
                {
                    found = true;
                    break;
                }
            }
            if (!found)
            {
                peek.End("corner-no-concealed-step", Now);
                return false;
            }
        }
        var goal = V(peek.Goal);
        bool clear = !Physics.Linecast(bot.Transform.EyePosition, known, Mask);
        var state = new CornerPeekFrame
        {
            Combat = f,
            GeometryFresh = true,
            Grounded = Ground,
            Hidden = !clear,
            Open = clear,
            LaneSafe = !peek.Moving || ClearWalk(bot.Position, goal, out _),
            AtGoal = (goal - bot.Position).sqrMagnitude < .16f,
            RouteValid = f.NativeRouteValid,
            Speed = Speed,
            SinceHit = bot.Medical.TimeSinceShot,
        };
        bool measuringStep = peek.Moving && peek.Trace.Style == "step";
        if (!peek.Observe(state, Peek, CornerPeek.Scope(f, jump.Active)))
        {
            StopPath();
            return false;
        }
        if (measuringStep && peek.Holding && peek.Trace.Arrived)
        {
            Report("M03", clear ? "reached firing opening" : "reached cover");
        }
        if (peek.WantsRoute)
        {
            goal = V(peek.Goal);
            if (!ClearWalk(bot.Position, goal, out var actual) || !Walk(actual) || !peek.Request(Now))
            {
                peek.End("corner-route-refused", Now);
                StopPath();
                return false;
            }
            Report("M03", peek.Trace.State);
        }
        if (peek.Moving && peek.MayJump(Now, Speed, (goal - bot.Position).magnitude, Ground, bot.Player.MovementContext.CanJump, Stamina))
        {
            peek.JumpAccepted(TryJump("M03", "peek", goal, 1.1f));
        }
        return true;
    }

    private static readonly int[] BothSides = { -1, 1 };

    private void Head(CombatStepFrame f, Vector3 side)
    {
        if (!Environment.CombatLeans)
        {
            if (lean.Active)
            {
                lean.End("disabled", Now);
            }
            if (appliedLean != LeanSetting.None)
            {
                SetLean(0);
            }
            return;
        }
        if (!lean.Active && Now < nextLean)
        {
            return;
        }
        var eye = bot.Transform.EyePosition;
        var lf = leanFrame ??= new CombatLeanFrame(f);
        lf.NativeLeanEnabled = bot.Mover.Lean.CanLeanByState;
        lf.NativeLeanOwned = bot.Mover.Lean.IsRaycastLeaning;
        lf.CornerPeek = peek.Active;
        lf.FirePause = pause.Pausing;
        lf.GeometryFresh = true;
        if (Now - measuredSidesAt >= .1f || (eye - measuredEye).sqrMagnitude > .01f || Vector3.Dot(measuredSide, side) < .99f)
        {
            measuredSidesAt = Now;
            measuredEye = eye;
            measuredSide = side;
            leftClear = !Physics.Raycast(eye, -side, .35f, Mask);
            rightClear = !Physics.Raycast(eye, side, .35f, Mask);
        }
        lf.LeftSafe = leftClear;
        lf.RightSafe = rightClear;
        lf.NativeTilt = bot.Player.MovementContext.Tilt;
        lf.SmoothedTilt = bot.Mover.Lean.LeanAngleValue.LastSmoothedValue;
        var bones = bot.Player.PlayerBones;
        var head = bones.Head.position;
        lf.HeadSource = "bone";
        var colliders = bones.BodyPartCollidersDictionary;
        if (
            colliders != null
            && colliders.TryGetValue(EBodyPartColliderType.HeadCommon, out var part)
            && part?.Collider is SphereCollider sphere
            && sphere.enabled
            && sphere.gameObject.activeInHierarchy
        )
        {
            head = sphere.transform.TransformPoint(sphere.center);
            lf.HeadSource = "collider";
        }
        lf.HeadLateral = Vector3.Dot(head - bot.Position, bot.Player.Transform.right);
        if (!lean.Active)
        {
            nextLean = Now + .25f;
            if (!lean.Begin(lf, Lean, Draw(), Draw(), Draw(), Draw(), Draw(), Draw()))
            {
                return;
            }
        }
        if (!lean.Observe(lf, Lean, Draw(), Draw()))
        {
            SetLean(0);
            return;
        }
        if (
            lean.Trace.HeadMotionObserved
            && appliedLean != LeanSetting.None
            && !lf.NativeLeanOwned
            && lean.Trace.Episode != observedLean
            && lf.NativeTilt * lean.Trace.Side > .5
        )
        {
            observedLean = lean.Trace.Episode;
            Report("M04", "tilt observed");
        }
        int sign = lean.Trace.Side;
        if ((sign < 0 && lf.LeftSafe || sign > 0 && lf.RightSafe) && !lf.NativeLeanOwned)
        {
            var prior = appliedLean;
            SetLean(sign);
            if (prior != appliedLean)
            {
                Report("M04", "lean");
            }
        }
    }

    internal bool NativeRushJump()
    {
        var velocity = Flat(bot.Player.Velocity);
        var landing = bot.Position + velocity.normalized * Mathf.Clamp(velocity.magnitude * .7f, 3, 6);
        return TryJump("SAIN", "rush", landing, (float)Jump.RushMinSpeed);
    }

    internal bool TryJump(string feature, string kind, Vector3 landing, float minSpeed)
    {
        if (!Environment.TacticalJumps || feature == "SAIN" && !Jump.NativeRush)
        {
            return TryNativeJump(feature, landing);
        }
        if (jump.Active)
        {
            jump.Observe(Ground, Now, P(bot.Position), Speed, Stamina, Jump);
        }
        if (!ClearWalk(bot.Position, landing, out var sampled) || HasLowCeiling())
        {
            return false;
        }
        var f = new TacticalJumpFrame
        {
            Now = Now,
            Feature = feature,
            Kind = kind,
            Action = bot.Decision.CurrentCombatDecision.CachedName(),
            Target = bot.GoalEnemy?.EnemyProfileId ?? "",
            Speed = Speed,
            ForwardSpeed = Vector3.Dot(Flat(bot.Player.Velocity), Flat(landing - bot.Position).normalized),
            MinSpeed = minSpeed,
            Stamina = Stamina,
            Position = P(bot.Position),
            Landing = P(sampled),
            Grounded = Ground,
            CanJump = bot.Player.MovementContext.CanJump,
            Clearance = true,
            ClearanceDetail = "clear",
        };
        if (!jump.Request(f, Jump, Draw))
        {
            return false;
        }
        bool accepted = bot.Mover.TryJump();
        jump.Result(accepted, Now);
        if (accepted)
        {
            Report("M12", "jump accepted");
        }
        return accepted;
    }

    private bool TryNativeJump(string feature, Vector3 landing)
    {
        if (feature == "M14" && (!ClearWalk(bot.Position, landing, out _) || HasLowCeiling()))
        {
            return false;
        }
        return bot.Mover.TryJump();
    }

    private bool HasLowCeiling()
    {
        return Physics.Raycast(bot.Transform.EyePosition, Vector3.up, .75f, Mask);
    }

    internal bool AirFireHeld()
    {
        if (!jump.Active)
        {
            return false;
        }
        jump.Observe(Ground, Now, P(bot.Position), Speed, Stamina, Jump);
        return jump.HoldFire;
    }

    internal void Shot()
    {
        if (pause.Pausing)
        {
            int before = pause.Trace.Shots;
            pause.Shot(Now);
            if (pause.Trace.Shots > before)
            {
                Report("M02", "shot");
            }
        }
        if (peek.Active)
        {
            peek.Shot(Now, bot.GoalEnemy?.CanShoot == true);
        }
        if (jump.Active)
        {
            int before = jump.Trace.AirShots;
            jump.Shot(Ground, Now);
            if (jump.Trace.AirShots > before)
            {
                Report("M12", "air shot");
            }
        }
        if (prefire.Active && prefireFrame != null)
        {
            int before = prefire.Trace.ActualShots;
            prefire.Shot(prefireFrame, Prefire);
            if (prefire.Trace.ActualShots > before)
            {
                if (before == 0)
                {
                    bot.ReplayExecution("M06", "first shot");
                }
                Report("M06", "shot");
            }
        }
    }

    internal void ResetAction()
    {
        confirmedWeaveUntil = 0f;
        confirmedWeaveTarget = null;
        weave.End("action-ended");
        if (step.Active)
        {
            step.End("action-ended", Now);
        }
        if (peek.Active)
        {
            peek.End("action-ended", Now);
        }
        if (pause.Pausing || pause.Waiting)
        {
            pause.End("action-ended");
        }
        if (lean.Active)
        {
            lean.End("action-ended", Now);
        }
        EndChase("action-ended");
        if (appliedLean != LeanSetting.None)
        {
            SetLean(0);
        }
        if (watch.Active)
        {
            watch.End("action-ended");
        }
        if (hold.Active)
        {
            hold.End("action-ended", new HoldAngleFrame { Now = Now }, Hold, false);
        }
        peekSpot?.Reset();
        StopPath();
        previousEnemy = null;
    }

    private static SAIN.Preset.Shared.GlobalSettings.Categories.General.TacticalEnvironmentSettings Environment
    {
        get { return SAINPlugin.LoadedPreset.GlobalSettings.General.TacticalEnvironment; }
    }
}
