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
    private readonly CombatStep _step = new();
    private readonly FirePause _pause = new();
    private readonly CornerPeek _peek = new();
    private readonly CombatLean _lean = new();
    private readonly CornerChase _chase = new();
    private readonly CornerPrefire _prefire = new();
    private readonly ChaseObservation _sight = new();
    private readonly TacticalJumpPolicy _jump = new();
    private readonly RetreatWeavePolicy _weave = new();
    private readonly AngleWatch _watch = new();
    private readonly HoldAngle _hold = new();
    private readonly NavMeshPath _route = new();
    private NavMeshPath _closeRoute;
    private SourcePeekSpot _peekSpot;
    private Enemy _previousEnemy;
    private float _holdSince;
    private float _nextPath;
    private float _nextLean;
    private float _nextChase;
    private float _nextWatch;
    private float _nextStepAttempt;
    private Vector3 _chaseAim;
    private LeanSetting _appliedLean;
    private int _observedStep = -1;
    private int _observedLean = -1;
    private int _stepCandidate;
    private float _measuredSidesAt = -10;
    private Vector3 _measuredSide;
    private Vector3 _measuredEye;
    private bool _leftClear;
    private bool _rightClear;
    private static readonly CombatStepConfig _stepConfig = new();
    private static readonly FirePauseConfig _pauseConfig = new();
    private static readonly CornerPeekConfig _peekConfig = new();
    private static readonly CombatLeanConfig _leanConfig = new();
    private static readonly CornerChaseConfig _chaseConfig = new();
    private static readonly CornerPrefireConfig _prefireConfig = new();
    private static readonly TacticalJumpConfig _jumpConfig = new();
    private static readonly RetreatWeaveConfig _weaveConfig = new();
    private static readonly AngleWatchConfig _watchConfig = new();
    private static readonly HoldAngleConfig _holdConfig = new();

    internal static void ApplyDifficulty(SAIN.Preset.Shared.GlobalSettings.Categories.General.TacticalDifficultySettings settings)
    {
        _prefireConfig.Chance = settings.PrefireChance;
        _chaseConfig.Cooldown = settings.ChaseCooldown;
        foreach (var value in settings.ChaseChance)
        {
            _chaseConfig.Chances[value.Key.ToString()] = value.Value;
        }
        _peekConfig.Chance = settings.PeekChance;
        _peekConfig.CooldownMin = settings.PeekCooldownMin;
        _peekConfig.CooldownMax = settings.PeekCooldownMax;
        _leanConfig.Chance = settings.LeanChance;
        _leanConfig.CooldownMin = settings.LeanCooldownMin;
        _leanConfig.CooldownMax = settings.LeanCooldownMax;
        _feintConfig.PeekChance = settings.FeintPeekChance;
        _feintConfig.MagazineChance = settings.FeintMagazineChance;
        _feintConfig.RetryDelay = settings.FeintRetry;
        _relocateConfig.Chance = settings.RelocationChance;
        _relocateConfig.RetryDelay = settings.RelocationRetry;
        _jumpConfig.AirShotChance = settings.AirShotChance;
    }

    private readonly CombatStepFrame _frame = new();
    private readonly FirePauseFrame _fireFrame = new();
    private CombatLeanFrame _leanFrame;
    private static readonly Func<double> _draw = () => Random.value;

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
        if (_step.Trace is { } stepTrace && stepTrace.Target == target)
        {
            journal.Detail(bot, "M01", "snapshot", stepTrace, stepTrace.Target);
        }
        if (_pause.Trace is { } pauseTrace && pauseTrace.Target == target)
        {
            journal.Detail(bot, "M02", "snapshot", pauseTrace, pauseTrace.Target);
        }
        if (_peek.Trace is { } peekTrace && peekTrace.Target == target)
        {
            journal.Detail(bot, "M03", "snapshot", peekTrace, peekTrace.Target);
        }
        if (_lean.Trace is { } leanTrace && leanTrace.Target == target)
        {
            journal.Detail(bot, "M04", "snapshot", leanTrace, leanTrace.Target);
        }
        if (_chase.Trace is { } chaseTrace && chaseTrace.Target == target)
        {
            journal.Detail(bot, "M05", "snapshot", chaseTrace, chaseTrace.Target);
        }
        if (_prefire.Trace is { } prefireTrace && prefireTrace.Target == target)
        {
            journal.Detail(bot, "M06", "snapshot", prefireTrace, prefireTrace.Target);
        }
        if (_watch.Trace is { } watchTrace && watchTrace.Target == target)
        {
            journal.Detail(bot, "M07", "snapshot", watchTrace, watchTrace.Target);
        }
        if (_hold.Trace is { } holdTrace && holdTrace.Target == target)
        {
            journal.Detail(bot, "M08", "snapshot", holdTrace, holdTrace.Target);
        }
        if (
            _weave.Fresh(Now)
            && _weave.Trace is { } weaveTrace
            && weaveTrace.Target == target
            && (!_weave.Active || bot.Player.IsSprintEnabled && weaveTrace.Action == bot.Decision.CurrentCombatDecision.CachedName())
        )
        {
            journal.Detail(bot, "M11", "snapshot", weaveTrace, weaveTrace.Target);
        }
        if (_jump.Trace is { } jumpTrace && jumpTrace.Target == target)
        {
            journal.Detail(bot, "M12", "snapshot", jumpTrace, jumpTrace.Target);
        }
        if (_relocation?.Trace is { } relocationTrace && relocationTrace.Target == target)
        {
            journal.Detail(bot, "M13", "snapshot", relocationTrace, relocationTrace.Target);
        }
        if (_feint?.Trace is { } feintTrace && feintTrace.Target == target)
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
        _frame.Now = Now;
        _frame.Position = P(bot.Position);
        _frame.Target = e.EnemyProfileId;
        _frame.Visible = e.IsVisible;
        _frame.Distance = e.RealDistance;
        _frame.Known = known == null ? default : P(known.Position);
        _frame.ContactAge = e.IsVisible ? 0 : e.TimeSinceSeen;
        _frame.Source = known == null ? "" : "personal-vision";
        _frame.Action = action;
        _frame.Personality = bot.Info.Personality.CachedName();
        _frame.Grounded = Ground;
        _frame.Sprinting = bot.Player.IsSprintEnabled;
        _frame.Ready = HandsFree;
        _frame.Immobile = bot.Player.IsInPronePose;
        _frame.NativeRouteValid = _closeRoute == null || bot.Mover.ActivePath == null || bot.Mover.FindTacticalRoute(_closeRoute) != null;
        if (e.IsVisible && known != null)
        {
            _sight.Sample(_frame.Target, true, _frame.Known, Now);
        }
        return _frame;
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
        _closeRoute = path;
        return true;
    }

    private void StopPath()
    {
        bot.Mover.CancelTacticalRoute(_closeRoute);
        _closeRoute = null;
    }

    private void SetLean(int side)
    {
        var next =
            side < 0 ? LeanSetting.Left
            : side > 0 ? LeanSetting.Right
            : LeanSetting.None;
        if (next != LeanSetting.None || bot.Mover.Lean.LeanDirection == _appliedLean)
        {
            bot.Mover.Lean.FastLean(next);
        }
        _appliedLean = next;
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
        if (Environment.CombatSteps && !_peek.Active && !_step.Active && Now >= _nextStepAttempt)
        {
            _nextStepAttempt = Now + .2f;
            if (_step.Begin(f, _stepConfig, _draw(), _draw(), _draw()))
            {
                _stepCandidate = 0;
                _pause.Begin(_step.Trace.Episode, f.Target, Now, _draw(), _draw(), _pauseConfig);
                bool bold = f.Personality is "Chad" or "GigaChad" or "Wreckless";
                if (Environment.CornerPeeks && _peek.Begin(f, _step.Trace.Episode, _peekConfig, _draw(), _draw(), _draw(), _draw(), bold))
                {
                    bot.Mover.Stop();
                }
            }
        }
        if (_peek.Active && Corner(f, side))
        {
            return true;
        }
        Head(f, side);
        if (!_step.Active)
        {
            return false;
        }
        var w = (Weapon)bot.Player.HandsController.Item;
        if (
            _step.Trace.MovementObserved
            && _step.Trace.Episode != _observedStep
            && _closeRoute != null
            && bot.Mover.ActivePath is { Moving: true } active
            && ReferenceEquals(active.NavMeshPath, _closeRoute)
        )
        {
            _observedStep = _step.Trace.Episode;
            Report("M01", "displaced on owned route");
        }
        if (!_step.Observe(f, _stepConfig, _pause.Pausing))
        {
            StopPath();
            _pause.End("movement-ended");
            return false;
        }
        var pf = _fireFrame;
        pf.Now = Now;
        pf.SequenceDeadline = _step.Deadline;
        pf.Target = f.Target;
        pf.Action = action;
        pf.Known = f.Known;
        pf.ContactAge = f.ContactAge;
        pf.Distance = f.Distance;
        pf.SinceHit = bot.Medical.TimeSinceShot;
        pf.Speed = Speed;
        pf.CompletedSteps = _step.Trace.CompletedSteps;
        pf.Weapon = w.Id.ToString();
        pf.Mode = w.SelectedFireMode is Weapon.EFireMode.single or Weapon.EFireMode.doubleaction ? "single" : "automatic";
        pf.Shooting = bot.BotOwner.ShootData.Shooting;
        pf.CanFire = bot.ManualShoot.CanShoot(checkFF: false);
        pf.RouteFree = bot.Mover.ActivePath == null || bot.Mover.FindTacticalRoute(_closeRoute) != null;
        if (_pause.Pausing)
        {
            if (!pf.RouteFree)
            {
                _pause.End("pause-route-replaced");
                _step.End("movement-route-replaced", Now);
                return false;
            }
            bool settled = _pause.Trace.StopObserved;
            if (_pause.Observe(pf, _pauseConfig))
            {
                if (!settled && _pause.Trace.StopObserved)
                {
                    Report("M02", "stop observed");
                }
                ApplyFiringPauseInput();
                return true;
            }
            _step.ResumeAfterPause(Now);
        }
        if (Environment.FirePauses && _pause.TryStart(pf, _pauseConfig))
        {
            if (!bot.Mover.TryStopForFiringPause(_closeRoute))
            {
                _pause.End("pause-route-replaced");
                _step.End("movement-route-replaced", Now);
                _closeRoute = null;
                return false;
            }
            _closeRoute = null;
            _pause.ConfirmRequest();
            ApplyFiringPauseInput();
            Report("M02", "stopped");
            return true;
        }
        if (Now >= _nextPath && Now >= _step.StepDeadline)
        {
            _nextPath = Now + .06f;
            int sign = (_step.Trace.Requests & 1) == 0 ? 1 : -1;
            var candidate = CombatStep.Candidate(
                f.Position,
                _step.Anchor,
                f.Known,
                _stepCandidate,
                sign,
                _stepConfig.Radius,
                out var direction
            );
            if (direction.Length > 0 && ClearWalk(bot.Position, V(candidate), out var goal) && Walk(goal))
            {
                if (_step.Request(P(goal), direction, Now, _draw(), _stepConfig))
                {
                    _stepCandidate = 0;
                    Report("M01", "walk");
                    return true;
                }
                StopPath();
            }
            if (++_stepCandidate < 6 && direction.Length > 0)
            {
                return true;
            }
            _step.End("movement-no-clear-route", Now);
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
        if (_peek.Trace.State == "planning" && _peek.SettleOrigin(f.Position, Speed, Ground, Now))
        {
            bool found = false;
            foreach (int d in _bothSides)
            {
                if (
                    ClearWalk(bot.Position, bot.Position + side * d, out var hide)
                    && Physics.Linecast(hide + Vector3.up * 1.2f, known, Mask)
                    && !Physics.Linecast(bot.Transform.EyePosition, known, Mask)
                    && _peek.Plan(P(hide), _peek.Trace.RequestedStyle, Now)
                )
                {
                    found = true;
                    break;
                }
            }
            if (!found)
            {
                _peek.End("corner-no-concealed-step", Now);
                return false;
            }
        }
        var goal = V(_peek.Goal);
        bool clear = !Physics.Linecast(bot.Transform.EyePosition, known, Mask);
        var state = new CornerPeekFrame
        {
            Combat = f,
            GeometryFresh = true,
            Grounded = Ground,
            Hidden = !clear,
            Open = clear,
            LaneSafe = !_peek.Moving || ClearWalk(bot.Position, goal, out _),
            AtGoal = (goal - bot.Position).sqrMagnitude < .16f,
            RouteValid = f.NativeRouteValid,
            Speed = Speed,
            SinceHit = bot.Medical.TimeSinceShot,
        };
        bool measuringStep = _peek.Moving && _peek.Trace.Style == "step";
        if (!_peek.Observe(state, _peekConfig, CornerPeek.Scope(f, _jump.Active)))
        {
            StopPath();
            return false;
        }
        if (measuringStep && _peek.Holding && _peek.Trace.Arrived)
        {
            Report("M03", clear ? "reached firing opening" : "reached cover");
        }
        if (_peek.WantsRoute)
        {
            goal = V(_peek.Goal);
            if (!ClearWalk(bot.Position, goal, out var actual) || !Walk(actual) || !_peek.Request(Now))
            {
                _peek.End("corner-route-refused", Now);
                StopPath();
                return false;
            }
            Report("M03", _peek.Trace.State);
        }
        if (_peek.Moving && _peek.MayJump(Now, Speed, (goal - bot.Position).magnitude, Ground, bot.Player.MovementContext.CanJump, Stamina))
        {
            _peek.JumpAccepted(TryJump("M03", "peek", goal, 1.1f));
        }
        return true;
    }

    private static readonly int[] _bothSides = { -1, 1 };

    private void Head(CombatStepFrame f, Vector3 side)
    {
        if (!Environment.CombatLeans)
        {
            if (_lean.Active)
            {
                _lean.End("disabled", Now);
            }
            if (_appliedLean != LeanSetting.None)
            {
                SetLean(0);
            }
            return;
        }
        if (!_lean.Active && Now < _nextLean)
        {
            return;
        }
        var eye = bot.Transform.EyePosition;
        var lf = _leanFrame ??= new CombatLeanFrame(f);
        lf.NativeLeanEnabled = bot.Mover.Lean.CanLeanByState;
        lf.NativeLeanOwned = bot.Mover.Lean.IsRaycastLeaning;
        lf.CornerPeek = _peek.Active;
        lf.FirePause = _pause.Pausing;
        lf.GeometryFresh = true;
        if (Now - _measuredSidesAt >= .1f || (eye - _measuredEye).sqrMagnitude > .01f || Vector3.Dot(_measuredSide, side) < .99f)
        {
            _measuredSidesAt = Now;
            _measuredEye = eye;
            _measuredSide = side;
            _leftClear = !Physics.Raycast(eye, -side, .35f, Mask);
            _rightClear = !Physics.Raycast(eye, side, .35f, Mask);
        }
        lf.LeftSafe = _leftClear;
        lf.RightSafe = _rightClear;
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
        if (!_lean.Active)
        {
            _nextLean = Now + .25f;
            if (!_lean.Begin(lf, _leanConfig, _draw(), _draw(), _draw(), _draw(), _draw(), _draw()))
            {
                return;
            }
        }
        if (!_lean.Observe(lf, _leanConfig, _draw(), _draw()))
        {
            SetLean(0);
            return;
        }
        if (
            _lean.Trace.HeadMotionObserved
            && _appliedLean != LeanSetting.None
            && !lf.NativeLeanOwned
            && _lean.Trace.Episode != _observedLean
            && lf.NativeTilt * _lean.Trace.Side > .5
        )
        {
            _observedLean = _lean.Trace.Episode;
            Report("M04", "tilt observed");
        }
        int sign = _lean.Trace.Side;
        if ((sign < 0 && lf.LeftSafe || sign > 0 && lf.RightSafe) && !lf.NativeLeanOwned)
        {
            var prior = _appliedLean;
            SetLean(sign);
            if (prior != _appliedLean)
            {
                Report("M04", "lean");
            }
        }
    }

    internal bool NativeRushJump()
    {
        var velocity = Flat(bot.Player.Velocity);
        var landing = bot.Position + velocity.normalized * Mathf.Clamp(velocity.magnitude * .7f, 3, 6);
        return TryJump("SAIN", "rush", landing, (float)_jumpConfig.RushMinSpeed);
    }

    internal bool TryJump(string feature, string kind, Vector3 landing, float minSpeed)
    {
        if (!Environment.TacticalJumps || feature == "SAIN" && !_jumpConfig.NativeRush)
        {
            return TryNativeJump(feature, landing);
        }
        if (_jump.Active)
        {
            _jump.Observe(Ground, Now, P(bot.Position), Speed, Stamina, _jumpConfig);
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
        if (!_jump.Request(f, _jumpConfig, _draw))
        {
            return false;
        }
        bool accepted = bot.Mover.TryJump();
        _jump.Result(accepted, Now);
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
        if (!_jump.Active)
        {
            return false;
        }
        _jump.Observe(Ground, Now, P(bot.Position), Speed, Stamina, _jumpConfig);
        return _jump.HoldFire;
    }

    internal void Shot()
    {
        if (_pause.Pausing)
        {
            int before = _pause.Trace.Shots;
            _pause.Shot(Now);
            if (_pause.Trace.Shots > before)
            {
                Report("M02", "shot");
            }
        }
        if (_peek.Active)
        {
            _peek.Shot(Now, bot.GoalEnemy?.CanShoot == true);
        }
        if (_jump.Active)
        {
            int before = _jump.Trace.AirShots;
            _jump.Shot(Ground, Now);
            if (_jump.Trace.AirShots > before)
            {
                Report("M12", "air shot");
            }
        }
        if (_prefire.Active && _prefireFrame != null)
        {
            int before = _prefire.Trace.ActualShots;
            _prefire.Shot(_prefireFrame, _prefireConfig);
            if (_prefire.Trace.ActualShots > before)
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
        _confirmedWeaveUntil = 0f;
        _confirmedWeaveTarget = null;
        _weave.End("action-ended");
        if (_step.Active)
        {
            _step.End("action-ended", Now);
        }
        if (_peek.Active)
        {
            _peek.End("action-ended", Now);
        }
        if (_pause.Pausing || _pause.Waiting)
        {
            _pause.End("action-ended");
        }
        if (_lean.Active)
        {
            _lean.End("action-ended", Now);
        }
        EndChase("action-ended");
        if (_appliedLean != LeanSetting.None)
        {
            SetLean(0);
        }
        if (_watch.Active)
        {
            _watch.End("action-ended");
        }
        if (_hold.Active)
        {
            _hold.End("action-ended", new HoldAngleFrame { Now = Now }, _holdConfig, false);
        }
        _peekSpot?.Reset();
        StopPath();
        _previousEnemy = null;
    }

    private static SAIN.Preset.Shared.GlobalSettings.Categories.General.TacticalEnvironmentSettings Environment
    {
        get { return SAINPlugin.LoadedPreset.GlobalSettings.General.TacticalEnvironment; }
    }
}
