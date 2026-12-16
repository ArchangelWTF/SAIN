using System;
using EFT.InventoryLogic;
using SAIN.Helpers;
using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.Classes.Tactics.Contact;
using SAIN.SAINComponent.Classes.WeaponFunction;
using UnityEngine;
using UnityEngine.AI;

namespace SAIN.SAINComponent.Classes.Tactics;

internal sealed partial class ContactManeuvers
{
    private Vector3? _lastReplayPeek;
    private float _confirmedWeaveUntil;
    private string _confirmedWeaveTarget;
    private string _confirmedWeaveContext;

    internal bool WithdrawalWeaving
    {
        get
        {
            return _confirmedWeaveUntil > Now
                && _confirmedWeaveTarget == bot.GoalEnemy?.EnemyProfileId
                && bot.Player.IsSprintEnabled
                && _weave.Active
                && _weave.Fresh(Now)
                && _weave.Trace.Context == _confirmedWeaveContext;
        }
    }

    private CornerPrefireFrame _prefireFrame;
    private AngleWatchFrame _watchFrame;
    private HoldAngleFrame _holdFrame;
    private readonly AngleCandidate[] _angles = { new(), new() };
    private float _nextExposureCheck;
    private bool _exposedToOtherContact;
    private float _nextRetreatCheck;
    private RetreatWeaveFrame _retreat;
    private NavMeshPath _chaseRoute;
    private Vector3 _chaseCorner;
    private Vector3 _chaseExit;
    private Vector3 _chaseGoal;
    private bool _chasingWide;
    private bool _ownsPrefire;
    private readonly CornerChaseFrame _chaseFrame = new();

    internal void ObserveChaseSight(Enemy e)
    {
        if (_chase.Active || _chaseRoute != null || _ownsPrefire)
        {
            EndChase("contact-reacquired");
        }
        if (e?.IsVisible == true && e.KnownPlaces.LastSeenPlace is { } place)
        {
            _sight.Sample(e.EnemyProfileId, true, P(place.Position), Now);
        }
    }

    private void EndChase(string reason)
    {
        if (_chase.Active)
        {
            _chase.End(reason, Now);
        }
        if (_prefire.Active)
        {
            _prefire.End(reason);
        }
        ReleasePrefire();
        if (_chaseRoute != null)
        {
            bot.Mover.CancelTacticalRoute(_chaseRoute);
        }
        _chaseRoute = null;
        if (_appliedLean != LeanSetting.None)
        {
            SetLean(0);
        }
    }

    private void ReleasePrefire()
    {
        if (_ownsPrefire && bot.ManualShoot.Reason == EShootReason.Suppress && bot.ManualShoot.ShootPosition == _chaseAim)
        {
            bot.ManualShoot.Reset();
        }
        _ownsPrefire = false;
    }

    internal bool Pursue(Enemy e)
    {
        if (!Eligible(e) || !Environment.CornerChases || bot.BotOwner.Memory.IsUnderFire)
        {
            EndChase("native-priority");
            return false;
        }
        var f = Capture(e, "RushEnemy");
        if (e.IsVisible)
        {
            ObserveChaseSight(e);
            return false;
        }
        if (_chase.Active && _chase.Trace.Target != e.EnemyProfileId)
        {
            EndChase("contact-replaced");
        }
        if (
            e.Seen
            && e.KnownPlaces.LastSeenPlace is { } remembered
            && (_sight.Target != e.EnemyProfileId || Now - e.TimeSinceSeen > _sight.SeenAt + .1)
        )
        {
            _sight.Sample(e.EnemyProfileId, true, P(remembered.Position), Now - e.TimeSinceSeen);
        }
        _sight.Sample(e.EnemyProfileId, false, default, Now);
        if (!_sight.Lost || Now < _nextChase && !_chase.Active)
        {
            return false;
        }
        var cf = _chaseFrame;
        cf.Combat = f;
        cf.ObservationEpisode = _sight.Episode;
        cf.SeenAt = _sight.SeenAt;
        cf.Speed = Speed;
        cf.Stamina = Stamina;
        f.Known = _sight.Known;
        if (!_chase.Active)
        {
            _nextChase = Now + .25f;
            if (e.KnownPlaces.LastKnownPosition is not Vector3 known || e.Path.PathToEnemyStatus != NavMeshPathStatus.PathComplete)
            {
                return false;
            }
            var visibleCorner = e.VisiblePathPoint;
            _chaseCorner = visibleCorner ?? known;
            _chaseExit = known;
            cf.PathLength = e.Path.PathLength;
            cf.RealCorner = true;
            cf.Healthy = bot.Memory.Health.HealthStatus == ETagStatus.Healthy;
            cf.Hurt = !cf.Healthy;
            cf.CanJump =
                bot.Player.MovementContext.CanJump
                && bot.Player.MovementContext.CanSprint
                && bot.Info.FileSettings.Move.JUMP_TOGGLE
                && TacticalPresetPermissions.Jump;
            cf.Weakness = EnemyWeakness.Score(bot, e);
            cf.AmmoRatio = SAINBotSuppressClass.CalcAmmoRatio(bot.BotOwner, out int loaded, out int capacity);
            var heard = e.KnownPlaces.LastHeardPlace;
            cf.PrefireEnabled = Environment.CornerPrefire;
            cf.ReadPrefireOpportunity(
                _prefireConfig,
                loaded,
                capacity,
                visibleCorner.HasValue ? Vector3.Distance(V(_sight.Known), _chaseCorner) : double.PositiveInfinity,
                Now - _sight.SeenAt,
                heard?.TimeSincePositionUpdated ?? float.PositiveInfinity,
                heard == null ? double.PositiveInfinity : Vector3.Distance(heard.Position, _chaseCorner)
            );
            cf.AngleHeld = e.Status.TimeLastShotAtMe > 0 && Now - e.Status.TimeLastShotAtMe < 3;
            if (!_chase.Begin(cf, _chaseConfig, _draw(), _draw(), _draw() < .5 ? -1 : 1))
            {
                return false;
            }
            _chaseAim = V(_chase.Known) + Vector3.up * 1.3f;
            _chasingWide = _chase.Trace.Style == "pie" && TryWideChaseLeg();
            if (!_chasingWide)
            {
                if (_chase.Trace.Style == "pie")
                {
                    _chase.Fallback("wide route unavailable");
                }
                if (!RequestChaseLeg(_chaseExit))
                {
                    EndChase("native-route-refused");
                    return false;
                }
            }
        }
        bool hadMoved = _chase.Trace.MovementObserved;
        if (!_chase.Observe(cf, _chaseConfig))
        {
            EndChase("observation-ended");
            return false;
        }
        if (!hadMoved && _chase.Trace.Requested && _chase.Trace.MovementObserved)
        {
            bot.ReplayExecution("M05", "pursuit observed");
        }
        if ((bot.Position - _chaseGoal).sqrMagnitude <= .25f * .25f)
        {
            bot.Mover.CancelTacticalRoute(_chaseRoute);
            _chaseRoute = null;
            if (!_chasingWide || !RequestChaseLeg(_chaseExit))
            {
                EndChase("chase-leg-ended");
                return false;
            }
            _chasingWide = false;
        }
        else if (bot.Mover.FindTacticalRoute(_chaseRoute) == null)
        {
            EndChase("route-replaced");
            return false;
        }
        if (_chase.Trace.Style == "lean-in")
        {
            SetLean(_chase.Trace.Side);
        }
        if (
            _chase.Trace.Style == "jump"
            && _chase.MayJump(Now, Speed, (_chaseCorner - bot.Position).magnitude, Ground, cf.CanJump, Stamina, _chaseConfig)
        )
        {
            _chase.JumpResult(TryJump("M05", "chase", _chaseExit, (float)_chaseConfig.JumpMinSpeed), Now);
        }
        if (_chase.Trace.Style == "prefire" && Environment.CornerPrefire)
        {
            PrefireCorner(e, cf, _chaseCorner);
        }
        return true;
    }

    private bool TryWideChaseLeg()
    {
        var forward = Flat(_chaseCorner - bot.Position).normalized;
        var lateral = Vector3.Cross(Vector3.up, forward) * (float)_chaseConfig.WideOffset;
        foreach (var side in _bothSides)
        {
            var point = _chaseCorner - forward * 1.2f + lateral * side;
            if (
                NavMesh.SamplePosition(point, out var hit, .8f, NavMesh.AllAreas)
                && !NavMesh.Raycast(bot.Position, hit.position, out _, NavMesh.AllAreas)
                && RequestChaseLeg(hit.position)
            )
            {
                return true;
            }
        }
        return false;
    }

    private bool RequestChaseLeg(Vector3 goal)
    {
        if (!bot.Mover.CanGoToPoint(goal, out var plan, true) || plan.status != NavMeshPathStatus.PathComplete)
        {
            return false;
        }
        var points = plan.corners;
        if (
            points.Length < 2
            || (points[points.Length - 1] - goal).sqrMagnitude > .8f * .8f
            || !CornerChase.Route(P(bot.Position), P(goal), Array.ConvertAll(points, P), true, _chaseConfig.PathLimit, out _)
        )
        {
            return false;
        }
        bool accepted =
            _chase.Trace.Style == "jump"
                ? bot.Mover.RunToPointByWay(plan, true, .1f, ESprintUrgency.High, false)
                : bot.Mover.WalkToPointByWay(plan, true, .1f, false);
        if (!accepted)
        {
            return false;
        }
        _chaseRoute = plan;
        _chaseGoal = points[points.Length - 1];
        _chase.Request(P(_chaseGoal));
        Report("M05", _chase.Trace.Style);
        return true;
    }

    internal bool SteerChase()
    {
        if (!_chase.Active)
        {
            return false;
        }
        bot.Steering.LookToPoint(_chaseAim);
        return true;
    }

    private void PrefireCorner(Enemy e, CornerChaseFrame cf, Vector3 corner)
    {
        var w = (Weapon)bot.Player.HandsController.Item;
        SAINBotSuppressClass.CalcAmmoRatio(bot.BotOwner, out int loaded, out int capacity);
        var muzzle = bot.Transform.WeaponData.FirePort;
        var f = _prefireFrame ??= new();
        f.Now = Now;
        f.SeenAt = cf.SeenAt;
        f.ParentDeadline = _chase.Deadline;
        f.ParentEpisode = _chase.Trace.Episode;
        f.ParentActive = _chase.Active;
        f.ParentStyle = _chase.Trace.Style;
        f.Ammo = loaded;
        f.Capacity = capacity;
        f.Weapon = w.Id.ToString();
        f.Mode = w.SelectedFireMode.CachedName();
        f.Automatic = w.SelectedFireMode == Weapon.EFireMode.fullauto;
        f.Aim = P(_chaseAim);
        f.Known = _chase.Known;
        f.Target = e.EnemyProfileId;
        f.CornerDistance = (corner - bot.Position).magnitude;
        f.KnownCornerDistance = (corner - V(cf.Combat.Known)).magnitude;
        f.Clear = !Physics.Linecast(muzzle, _chaseAim, Mask);
        f.Aligned = bot.Steering.AngleToPointFromLookDir(_chaseAim) <= 10f;
        // TryShoot performs the live friendly-fire, aim and gun checks on the actual request.
        if (!_prefire.Active && !_prefire.Begin(f, _prefireConfig, _draw()))
        {
            ReleasePrefire();
            return;
        }
        if (!f.Clear || !f.Aligned)
        {
            ReleasePrefire();
            return;
        }
        if (!_prefire.Observe(f, _prefireConfig) || !_prefire.Request(f, _prefireConfig) || !_prefire.AuthorizeRequest(f, _prefireConfig))
        {
            return;
        }
        bool accepted = bot.ManualShoot.TryShoot(e, _chaseAim, true, EShootReason.Suppress);
        _prefire.Result(accepted);
        if (accepted)
        {
            _ownsPrefire = true;
            Report("M06", "burst accepted");
        }
    }

    internal bool WatchApproach(Enemy e)
    {
        if (!Eligible(e) || e.IsVisible || (!Environment.WatchApproach && !Environment.OpenAngles))
        {
            if (_watch.Active || _hold.Active)
            {
                ResetAction();
            }
            return false;
        }
        var seen = e.KnownPlaces.LastSeenPlace;
        var heard = e.KnownPlaces.LastHeardPlace;
        var place = seen == null || heard != null && heard.TimeSincePositionUpdated < seen.TimeSincePositionUpdated ? heard : seen;
        if (place == null || place.TimeSincePositionUpdated > 25)
        {
            return false;
        }
        if (_previousEnemy != e)
        {
            ResetAction();
            _previousEnemy = e;
            _holdSince = Now;
            _nextWatch = 0;
            _nextExposureCheck = 0;
        }
        var eye = bot.Transform.EyePosition;
        var muzzle = bot.Transform.WeaponData.FirePort;
        var pos = bot.Position;
        var aim = place.Position + Vector3.up * 1.2f;
        var source = ReferenceEquals(place, seen) ? "personal-vision" : "personal-hearing";
        bool newWatchSample = false;
        if (Now >= _nextWatch)
        {
            _nextWatch = Now + (float)_watchConfig.Refresh;
            var direction = bot.Player.LookDirection;
            var path = e.Path.PathCorners;
            int n = e.Path.PathCornerCount;
            var approach = path != null && n >= 3 && n <= path.Length ? path[n - 2] + Vector3.up * 1.2f : aim;
            _angles[0].Id = "known approach";
            _angles[0].Kind = "corner";
            _angles[0].Aim = P(approach);
            _angles[0].Clear = !Physics.Linecast(eye, approach, Mask);
            _angles[1].Id = "remembered direction";
            _angles[1].Kind = "pitch";
            _angles[1].Aim = P(aim);
            _angles[1].Clear = !Physics.Linecast(eye, aim, Mask);
            var wf = _watchFrame ??= new();
            wf.Now = wf.GeometryAt = Now;
            wf.ObservedAt = Now - place.TimeSincePositionUpdated;
            wf.Target = e.EnemyProfileId;
            wf.Source = source;
            wf.Action = "Freeze";
            wf.Known = P(place.Position);
            wf.Position = P(pos);
            wf.Origin = P(eye);
            wf.NativeDirection = P(direction);
            wf.ObservedDirection = P((aim - eye).normalized);
            wf.Moving = Speed > .3f;
            wf.WallBlocked = Physics.Raycast(eye, direction, (float)_watchConfig.StillWall, Mask);
            wf.Candidates = _angles;
            _watch.DescribeAlternatives = bot.DiagnosticJournal != null;
            if (Environment.WatchApproach)
            {
                newWatchSample = _watch.Tick(wf, _watchConfig);
            }
            var hf = _holdFrame ??= new();
            hf.Now = hf.GeometryAt = Now;
            hf.ObservedAt = wf.ObservedAt;
            hf.Target = wf.Target;
            hf.Source = source;
            hf.Position = wf.Position;
            hf.Known = wf.Known;
            hf.HoldStarted = _holdSince;
            hf.Pose = bot.Player.PoseLevel;
            hf.Speed = Speed;
            hf.EyesClear = _angles[0].Clear;
            hf.MuzzleClear = !Physics.Linecast(muzzle, approach, Mask);
            if (Environment.OpenAngles && e.VisiblePathPoint.HasValue && !_hold.Active)
            {
                _hold.Begin(hf, _holdConfig);
            }
        }
        if (Environment.OpenAngles && _hold.Active && e.VisiblePathPoint is Vector3 corner)
        {
            var aimPastCorner = CornerSightline.PastCorner(bot.Transform.WeaponRoot, corner, place.Position, bot.LookDirection);
            if (Now >= _nextExposureCheck)
            {
                _nextExposureCheck = Now + .5f;
                _exposedToOtherContact = AnotherContactCanSeeBot(e);
            }
            var spot = _peekSpot ??= new SourcePeekSpot(bot, "hold-angle");
            bool moving = (!_exposedToOtherContact || spot.Moving) && spot.Tick(aimPastCorner, corner, (float)_holdConfig.MaxStep);
            bool standing = spot.StandToSee && _holdConfig.AdjustPose;
            if (standing)
            {
                bot.Mover.SetTargetPose(1f);
            }
            _hold.SourceObservation(moving, standing, P(spot.Destination ?? pos), spot.Attempts);
            _hold.Requested(standing, moving);
            if (
                moving
                && spot.Destination is Vector3 destination
                && _lastReplayPeek != destination
                && bot.Mover.ActivePath is { Moving: true } path
                && (path.Destination - destination).sqrMagnitude < .25f
                && Vector3.Dot(Flat(bot.Player.Velocity), Flat(destination - pos).normalized) > .1f
            )
            {
                _lastReplayPeek = destination;
                bot.ReplayExecution("M08", "step observed");
            }
            if (!moving)
            {
                _lastReplayPeek = null;
            }
            if (moving || standing)
            {
                Report("M08", moving ? "step" : "stand");
            }
            bot.Steering.LookToPoint(aimPastCorner);
            return true;
        }
        if (!_watch.Active || !Environment.WatchApproach)
        {
            return false;
        }
        bot.Steering.LookToPoint(V(_watch.Aim));
        if (newWatchSample)
        {
            Report("M07", _watch.Trace.Kind);
        }
        return true;
    }

    private bool AnotherContactCanSeeBot(Enemy goal)
    {
        foreach (var other in bot.EnemyController.KnownEnemies)
        {
            if (other == null || ReferenceEquals(goal, other))
            {
                continue;
            }
            if (other.IsVisible || other.InLineOfSight)
            {
                return true;
            }
            bool recent =
                other.Seen && other.TimeSinceSeen < 15f && other.RealDistance < 80f
                || other.Heard && other.TimeSinceHeard < 6f && other.RealDistance < 25f;
            if (
                recent
                && other.KnownPlaces.LastKnownPosition is Vector3 last
                && !Physics.Linecast(last + Vector3.up * 1.5f, bot.Transform.EyePosition, Mask)
            )
            {
                return true;
            }
        }
        return false;
    }

    internal Vector3? FilterRetreat(ref Vector3 direction, Vector3 destination)
    {
        var e = bot.GoalEnemy;
        if (
            !Environment.RetreatWeave
            || !Eligible(e)
            || bot.Decision.CurrentCombatDecision is not (ECombatDecision.SeekCover or ECombatDecision.Retreat or ECombatDecision.RunAway)
            || e.KnownPlaces.LastSeenPlace is not { } seen
            || !bot.Player.IsSprintEnabled
        )
        {
            if (_weave.Active)
            {
                _weave.End("native retreat ended");
            }
            return null;
        }
        var f = _retreat ??= new();
        var heading = Flat(direction).normalized;
        if (heading == Vector3.zero)
        {
            return null;
        }
        if (_weave.Active && !_weave.Fresh(Now))
        {
            _weave.End("movement sample expired");
        }
        var context = _weave.RouteContext(e.EnemyProfileId, P(destination));
        if (context != f.Context)
        {
            _nextRetreatCheck = 0;
        }
        if (Now >= _nextRetreatCheck)
        {
            _nextRetreatCheck = Now + (float)_weaveConfig.Refresh;
            var left = Quaternion.Euler(0, -(float)_weaveConfig.Angle, 0) * heading;
            var right = Quaternion.Euler(0, (float)_weaveConfig.Angle, 0) * heading;
            f.Left = ClearWalk(bot.Position, bot.Position + left, out _);
            f.Right = ClearWalk(bot.Position, bot.Position + right, out _);
            f.Straight = ClearWalk(bot.Position, bot.Position + heading, out _);
            f.LandingSafe = f.JumpSafe = f.Straight && !Physics.Raycast(bot.Transform.EyePosition, Vector3.up, .75f, Mask);
        }
        f.Now = Now;
        f.GeometryAge = Math.Max(0, Now - _nextRetreatCheck + (float)_weaveConfig.Refresh);
        f.VisionAge = e.IsVisible ? 0 : e.TimeSinceSeen;
        f.FireAge = e.Status.ShotAtMe ? Now - e.Status.TimeLastShotAtMe : 1000;
        f.Distance = (seen.Position - bot.Position).magnitude;
        f.RearAngle = Vector3.Angle(heading, Flat(seen.Position - bot.Position));
        f.Speed = Speed;
        f.ForwardDot = Vector3.Dot(heading, Flat(bot.Player.Velocity).normalized);
        f.GoalDistance = (destination - bot.Position).magnitude;
        f.GoalHeight = Mathf.Abs(destination.y - bot.Position.y);
        f.Action = bot.Decision.CurrentCombatDecision.CachedName();
        f.Target = e.EnemyProfileId;
        f.Source = "personal-vision";
        f.Context = context;
        f.Position = P(bot.Position);
        f.Known = P(seen.Position);
        f.Goal = P(destination);
        f.Sprinting = true;
        f.Grounded = Ground;
        f.CanJump = bot.Player.MovementContext.CanJump;
        f.AtCover = bot.Cover.CoverInUse?.BotInThisCover == true;
        float yaw = Vector3.SignedAngle(heading, Flat(bot.Player.Velocity), Vector3.up);
        f.ObservedYaw = yaw;
        if (!_weave.Tick(f, _weaveConfig, _draw))
        {
            return null;
        }
        var t = _weave.Trace;
        bool moved = t.Yaw != 0;
        if (moved)
        {
            direction = Quaternion.Euler(0, (float)t.Yaw, 0) * direction;
        }
        Vector3? lookPoint = null;
        if (moved || t.Pitch != 0)
        {
            // The sprint controller turns towards the gaze. Follow the cleared leg
            // instead of steering the upper body back down the original path.
            var leg = moved ? Flat(direction).normalized : heading;
            var lower = Quaternion.AngleAxis((float)t.Pitch, Vector3.Cross(Vector3.up, leg)) * leg;
            lookPoint = bot.Transform.EyePosition + lower * 5f;
        }
        _weave.Requested(moved, t.Pitch != 0, _weaveConfig);
        if (t.Jump is "switch" or "landing")
        {
            _weave.JumpResult(TryJump("M11", t.Jump, bot.Position + heading * 3, (float)_weaveConfig.JumpMinSpeed), Now);
        }
        if (_weave.ObserveMovement(P(heading)))
        {
            _confirmedWeaveUntil = Now + 2f;
            _confirmedWeaveTarget = e.EnemyProfileId;
            _confirmedWeaveContext = context;
            bot.DiagnosticJournal?.Detail(bot, "M11", "observed turn", t, t.Target);
            Report("M11", "weave");
            bot.ReplayExecution("M11", "direction changed");
        }
        return lookPoint;
    }
}
