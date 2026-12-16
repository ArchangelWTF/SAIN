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
    private Vector3? lastReplayPeek;
    private float confirmedWeaveUntil;
    private string confirmedWeaveTarget;
    private string confirmedWeaveContext;

    internal bool WithdrawalWeaving
    {
        get
        {
            return confirmedWeaveUntil > Now
                && confirmedWeaveTarget == bot.GoalEnemy?.EnemyProfileId
                && bot.Player.IsSprintEnabled
                && weave.Active
                && weave.Fresh(Now)
                && weave.Trace.Context == confirmedWeaveContext;
        }
    }

    private CornerPrefireFrame prefireFrame;
    private AngleWatchFrame watchFrame;
    private HoldAngleFrame holdFrame;
    private readonly AngleCandidate[] angles = { new(), new() };
    private float nextExposureCheck;
    private bool exposedToOtherContact;
    private float nextRetreatCheck;
    private RetreatWeaveFrame retreat;
    private NavMeshPath chaseRoute;
    private Vector3 chaseCorner;
    private Vector3 chaseExit;
    private Vector3 chaseGoal;
    private bool chasingWide;
    private bool ownsPrefire;
    private readonly CornerChaseFrame chaseFrame = new();

    internal void ObserveChaseSight(Enemy e)
    {
        if (chase.Active || chaseRoute != null || ownsPrefire)
        {
            EndChase("contact-reacquired");
        }
        if (e?.IsVisible == true && e.KnownPlaces.LastSeenPlace is { } place)
        {
            sight.Sample(e.EnemyProfileId, true, P(place.Position), Now);
        }
    }

    private void EndChase(string reason)
    {
        if (chase.Active)
        {
            chase.End(reason, Now);
        }
        if (prefire.Active)
        {
            prefire.End(reason);
        }
        ReleasePrefire();
        if (chaseRoute != null)
        {
            bot.Mover.CancelTacticalRoute(chaseRoute);
        }
        chaseRoute = null;
        if (appliedLean != LeanSetting.None)
        {
            SetLean(0);
        }
    }

    private void ReleasePrefire()
    {
        if (ownsPrefire && bot.ManualShoot.Reason == EShootReason.Suppress && bot.ManualShoot.ShootPosition == chaseAim)
        {
            bot.ManualShoot.Reset();
        }
        ownsPrefire = false;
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
        if (chase.Active && chase.Trace.Target != e.EnemyProfileId)
        {
            EndChase("contact-replaced");
        }
        if (
            e.Seen
            && e.KnownPlaces.LastSeenPlace is { } remembered
            && (sight.Target != e.EnemyProfileId || Now - e.TimeSinceSeen > sight.SeenAt + .1)
        )
        {
            sight.Sample(e.EnemyProfileId, true, P(remembered.Position), Now - e.TimeSinceSeen);
        }
        sight.Sample(e.EnemyProfileId, false, default, Now);
        if (!sight.Lost || Now < nextChase && !chase.Active)
        {
            return false;
        }
        var cf = chaseFrame;
        cf.Combat = f;
        cf.ObservationEpisode = sight.Episode;
        cf.SeenAt = sight.SeenAt;
        cf.Speed = Speed;
        cf.Stamina = Stamina;
        f.Known = sight.Known;
        if (!chase.Active)
        {
            nextChase = Now + .25f;
            if (e.KnownPlaces.LastKnownPosition is not Vector3 known || e.Path.PathToEnemyStatus != NavMeshPathStatus.PathComplete)
            {
                return false;
            }
            var visibleCorner = e.VisiblePathPoint;
            chaseCorner = visibleCorner ?? known;
            chaseExit = known;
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
                Prefire,
                loaded,
                capacity,
                visibleCorner.HasValue ? Vector3.Distance(V(sight.Known), chaseCorner) : double.PositiveInfinity,
                Now - sight.SeenAt,
                heard?.TimeSincePositionUpdated ?? float.PositiveInfinity,
                heard == null ? double.PositiveInfinity : Vector3.Distance(heard.Position, chaseCorner)
            );
            cf.AngleHeld = e.Status.TimeLastShotAtMe > 0 && Now - e.Status.TimeLastShotAtMe < 3;
            if (!chase.Begin(cf, Chase, Draw(), Draw(), Draw() < .5 ? -1 : 1))
            {
                return false;
            }
            chaseAim = V(chase.Known) + Vector3.up * 1.3f;
            chasingWide = chase.Trace.Style == "pie" && TryWideChaseLeg();
            if (!chasingWide)
            {
                if (chase.Trace.Style == "pie")
                {
                    chase.Fallback("wide route unavailable");
                }
                if (!RequestChaseLeg(chaseExit))
                {
                    EndChase("native-route-refused");
                    return false;
                }
            }
        }
        bool hadMoved = chase.Trace.MovementObserved;
        if (!chase.Observe(cf, Chase))
        {
            EndChase("observation-ended");
            return false;
        }
        if (!hadMoved && chase.Trace.Requested && chase.Trace.MovementObserved)
        {
            bot.ReplayExecution("M05", "pursuit observed");
        }
        if ((bot.Position - chaseGoal).sqrMagnitude <= .25f * .25f)
        {
            bot.Mover.CancelTacticalRoute(chaseRoute);
            chaseRoute = null;
            if (!chasingWide || !RequestChaseLeg(chaseExit))
            {
                EndChase("chase-leg-ended");
                return false;
            }
            chasingWide = false;
        }
        else if (bot.Mover.FindTacticalRoute(chaseRoute) == null)
        {
            EndChase("route-replaced");
            return false;
        }
        if (chase.Trace.Style == "lean-in")
        {
            SetLean(chase.Trace.Side);
        }
        if (
            chase.Trace.Style == "jump"
            && chase.MayJump(Now, Speed, (chaseCorner - bot.Position).magnitude, Ground, cf.CanJump, Stamina, Chase)
        )
        {
            chase.JumpResult(TryJump("M05", "chase", chaseExit, (float)Chase.JumpMinSpeed), Now);
        }
        if (chase.Trace.Style == "prefire" && Environment.CornerPrefire)
        {
            PrefireCorner(e, cf, chaseCorner);
        }
        return true;
    }

    private bool TryWideChaseLeg()
    {
        var forward = Flat(chaseCorner - bot.Position).normalized;
        var lateral = Vector3.Cross(Vector3.up, forward) * (float)Chase.WideOffset;
        foreach (var side in BothSides)
        {
            var point = chaseCorner - forward * 1.2f + lateral * side;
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
            || !CornerChase.Route(P(bot.Position), P(goal), Array.ConvertAll(points, P), true, Chase.PathLimit, out _)
        )
        {
            return false;
        }
        bool accepted =
            chase.Trace.Style == "jump"
                ? bot.Mover.RunToPointByWay(plan, true, .1f, ESprintUrgency.High, false)
                : bot.Mover.WalkToPointByWay(plan, true, .1f, false);
        if (!accepted)
        {
            return false;
        }
        chaseRoute = plan;
        chaseGoal = points[points.Length - 1];
        chase.Request(P(chaseGoal));
        Report("M05", chase.Trace.Style);
        return true;
    }

    internal bool SteerChase()
    {
        if (!chase.Active)
        {
            return false;
        }
        bot.Steering.LookToPoint(chaseAim);
        return true;
    }

    private void PrefireCorner(Enemy e, CornerChaseFrame cf, Vector3 corner)
    {
        var w = (Weapon)bot.Player.HandsController.Item;
        SAINBotSuppressClass.CalcAmmoRatio(bot.BotOwner, out int loaded, out int capacity);
        var muzzle = bot.Transform.WeaponData.FirePort;
        var f = prefireFrame ??= new();
        f.Now = Now;
        f.SeenAt = cf.SeenAt;
        f.ParentDeadline = chase.Deadline;
        f.ParentEpisode = chase.Trace.Episode;
        f.ParentActive = chase.Active;
        f.ParentStyle = chase.Trace.Style;
        f.Ammo = loaded;
        f.Capacity = capacity;
        f.Weapon = w.Id.ToString();
        f.Mode = w.SelectedFireMode.CachedName();
        f.Automatic = w.SelectedFireMode == Weapon.EFireMode.fullauto;
        f.Aim = P(chaseAim);
        f.Known = chase.Known;
        f.Target = e.EnemyProfileId;
        f.CornerDistance = (corner - bot.Position).magnitude;
        f.KnownCornerDistance = (corner - V(cf.Combat.Known)).magnitude;
        f.Clear = !Physics.Linecast(muzzle, chaseAim, Mask);
        f.Aligned = bot.Steering.AngleToPointFromLookDir(chaseAim) <= 10f;
        // TryShoot performs the live friendly-fire, aim and gun checks on the actual request.
        if (!prefire.Active && !prefire.Begin(f, Prefire, Draw()))
        {
            ReleasePrefire();
            return;
        }
        if (!f.Clear || !f.Aligned)
        {
            ReleasePrefire();
            return;
        }
        if (!prefire.Observe(f, Prefire) || !prefire.Request(f, Prefire) || !prefire.AuthorizeRequest(f, Prefire))
        {
            return;
        }
        bool accepted = bot.ManualShoot.TryShoot(e, chaseAim, true, EShootReason.Suppress);
        prefire.Result(accepted);
        if (accepted)
        {
            ownsPrefire = true;
            Report("M06", "burst accepted");
        }
    }

    internal bool WatchApproach(Enemy e)
    {
        if (!Eligible(e) || e.IsVisible || (!Environment.WatchApproach && !Environment.OpenAngles))
        {
            if (watch.Active || hold.Active)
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
        if (previousEnemy != e)
        {
            ResetAction();
            previousEnemy = e;
            holdSince = Now;
            nextWatch = 0;
            nextExposureCheck = 0;
        }
        var eye = bot.Transform.EyePosition;
        var muzzle = bot.Transform.WeaponData.FirePort;
        var pos = bot.Position;
        var aim = place.Position + Vector3.up * 1.2f;
        var source = ReferenceEquals(place, seen) ? "personal-vision" : "personal-hearing";
        bool newWatchSample = false;
        if (Now >= nextWatch)
        {
            nextWatch = Now + (float)Watch.Refresh;
            var direction = bot.Player.LookDirection;
            var path = e.Path.PathCorners;
            int n = e.Path.PathCornerCount;
            var approach = path != null && n >= 3 && n <= path.Length ? path[n - 2] + Vector3.up * 1.2f : aim;
            angles[0].Id = "known approach";
            angles[0].Kind = "corner";
            angles[0].Aim = P(approach);
            angles[0].Clear = !Physics.Linecast(eye, approach, Mask);
            angles[1].Id = "remembered direction";
            angles[1].Kind = "pitch";
            angles[1].Aim = P(aim);
            angles[1].Clear = !Physics.Linecast(eye, aim, Mask);
            var wf = watchFrame ??= new();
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
            wf.WallBlocked = Physics.Raycast(eye, direction, (float)Watch.StillWall, Mask);
            wf.Candidates = angles;
            watch.DescribeAlternatives = bot.DiagnosticJournal != null;
            if (Environment.WatchApproach)
            {
                newWatchSample = watch.Tick(wf, Watch);
            }
            var hf = holdFrame ??= new();
            hf.Now = hf.GeometryAt = Now;
            hf.ObservedAt = wf.ObservedAt;
            hf.Target = wf.Target;
            hf.Source = source;
            hf.Position = wf.Position;
            hf.Known = wf.Known;
            hf.HoldStarted = holdSince;
            hf.Pose = bot.Player.PoseLevel;
            hf.Speed = Speed;
            hf.EyesClear = angles[0].Clear;
            hf.MuzzleClear = !Physics.Linecast(muzzle, approach, Mask);
            if (Environment.OpenAngles && e.VisiblePathPoint.HasValue && !hold.Active)
            {
                hold.Begin(hf, Hold);
            }
        }
        if (Environment.OpenAngles && hold.Active && e.VisiblePathPoint is Vector3 corner)
        {
            var aimPastCorner = CornerSightline.PastCorner(bot.Transform.WeaponRoot, corner, place.Position, bot.LookDirection);
            if (Now >= nextExposureCheck)
            {
                nextExposureCheck = Now + .5f;
                exposedToOtherContact = AnotherContactCanSeeBot(e);
            }
            var spot = peekSpot ??= new SourcePeekSpot(bot, "hold-angle");
            bool moving = (!exposedToOtherContact || spot.Moving) && spot.Tick(aimPastCorner, corner, (float)Hold.MaxStep);
            bool standing = spot.StandToSee && Hold.AdjustPose;
            if (standing)
            {
                bot.Mover.SetTargetPose(1f);
            }
            hold.SourceObservation(moving, standing, P(spot.Destination ?? pos), spot.Attempts);
            hold.Requested(standing, moving);
            if (
                moving
                && spot.Destination is Vector3 destination
                && lastReplayPeek != destination
                && bot.Mover.ActivePath is { Moving: true } path
                && (path.Destination - destination).sqrMagnitude < .25f
                && Vector3.Dot(Flat(bot.Player.Velocity), Flat(destination - pos).normalized) > .1f
            )
            {
                lastReplayPeek = destination;
                bot.ReplayExecution("M08", "step observed");
            }
            if (!moving)
            {
                lastReplayPeek = null;
            }
            if (moving || standing)
            {
                Report("M08", moving ? "step" : "stand");
            }
            bot.Steering.LookToPoint(aimPastCorner);
            return true;
        }
        if (!watch.Active || !Environment.WatchApproach)
        {
            return false;
        }
        bot.Steering.LookToPoint(V(watch.Aim));
        if (newWatchSample)
        {
            Report("M07", watch.Trace.Kind);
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
            if (weave.Active)
            {
                weave.End("native retreat ended");
            }
            return null;
        }
        var f = retreat ??= new();
        var heading = Flat(direction).normalized;
        if (heading == Vector3.zero)
        {
            return null;
        }
        if (weave.Active && !weave.Fresh(Now))
        {
            weave.End("movement sample expired");
        }
        var context = weave.RouteContext(e.EnemyProfileId, P(destination));
        if (context != f.Context)
        {
            nextRetreatCheck = 0;
        }
        if (Now >= nextRetreatCheck)
        {
            nextRetreatCheck = Now + (float)Weave.Refresh;
            var left = Quaternion.Euler(0, -(float)Weave.Angle, 0) * heading;
            var right = Quaternion.Euler(0, (float)Weave.Angle, 0) * heading;
            f.Left = ClearWalk(bot.Position, bot.Position + left, out _);
            f.Right = ClearWalk(bot.Position, bot.Position + right, out _);
            f.Straight = ClearWalk(bot.Position, bot.Position + heading, out _);
            f.LandingSafe = f.JumpSafe = f.Straight && !Physics.Raycast(bot.Transform.EyePosition, Vector3.up, .75f, Mask);
        }
        f.Now = Now;
        f.GeometryAge = Math.Max(0, Now - nextRetreatCheck + (float)Weave.Refresh);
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
        if (!weave.Tick(f, Weave, Draw))
        {
            return null;
        }
        var t = weave.Trace;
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
        weave.Requested(moved, t.Pitch != 0, Weave);
        if (t.Jump is "switch" or "landing")
        {
            weave.JumpResult(TryJump("M11", t.Jump, bot.Position + heading * 3, (float)Weave.JumpMinSpeed), Now);
        }
        if (weave.ObserveMovement(P(heading)))
        {
            confirmedWeaveUntil = Now + 2f;
            confirmedWeaveTarget = e.EnemyProfileId;
            confirmedWeaveContext = context;
            bot.DiagnosticJournal?.Detail(bot, "M11", "observed turn", t, t.Target);
            Report("M11", "weave");
            bot.ReplayExecution("M11", "direction changed");
        }
        return lookPoint;
    }
}
