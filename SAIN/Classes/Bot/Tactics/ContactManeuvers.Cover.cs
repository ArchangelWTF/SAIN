using System;
using EFT;
using SAIN.Helpers;
using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.Classes.Mover;
using SAIN.SAINComponent.Classes.Tactics.Contact;
using SAIN.SAINComponent.Classes.WeaponFunction;
using UnityEngine;
using UnityEngine.AI;

namespace SAIN.SAINComponent.Classes.Tactics;

internal sealed partial class ContactManeuvers
{
    private int replayFeintEpisode = -1;
    private readonly RepositionCooldown repositionCooldown = new();
    private OutdoorRelocation relocation;
    private CoverFeintPolicy feint;
    private readonly RelocationFrame relocationFrame = new();
    private readonly CoverFeintFrame feintFrame = new();
    private static readonly OutdoorRelocationConfig Relocate = new();
    private static readonly CoverFeintConfig Feint = new();
    private float nextCoverRoll;
    private CandidateProbeClock coverProbes;
    private Enemy coverContact;
    private string relocationItem;
    private WeakReference<Grenade> releasedGrenade;
    private bool sampledRelocationThrow;
    private Vector3 expectedBlast;

    internal void ProjectileReleased(Grenade grenade)
    {
        if (relocationItem == null || grenade?.WeaponSource?.Id.ToString() != relocationItem)
        {
            return;
        }
        releasedGrenade = new WeakReference<Grenade>(grenade);
        relocation.Projectile(Now);
    }

    internal bool OwnsCoverAction
    {
        get { return relocation?.Active == true || feint?.Active == true; }
    }

    private float? feintSpeedBefore;
    private NavMeshPath feintRoute;

    internal Vector3? CoverLookPoint
    {
        get
        {
            return relocation?.Holding == true ? V(relocation.Known) + Vector3.up * 1.3f
                : feint?.Active == true ? V(feint.LookPoint) + Vector3.up * 1.3f
                : null;
        }
    }

    private bool ownsRelocationPose;
    private bool relocationMoveStarted;
    private NavMeshPath relocationRoute;
    private int feintCandidate;
    private int firstFeintSide;

    internal bool FeintPullBack(Enemy enemy)
    {
        return Environment.CoverFeints && Eligible(enemy) && feint?.Trace?.Target == enemy.EnemyProfileId && feint.ShouldPullBack(Now);
    }

    internal void RememberIncoming(Enemy e)
    {
        if (!Environment.Relocation || e == null || !e.EnemyKnown || !e.Seen && !e.Status.ShotMe && !e.Status.ShotAtMe)
        {
            return;
        }
        relocation ??= new(repositionCooldown);
        relocation.History.Observe(e.EnemyProfileId, e.Status.ShotMe || e.Status.ShotAtMe, e.Seen, e.TimeSinceSeen);
    }

    private bool ThrowingRelocationGrenade
    {
        get { return relocation?.Trace?.State == "throwing" && bot.BotOwner.WeaponManager.Grenades.ThrowindNow; }
    }

    internal bool CanContinueRelocation(Enemy enemy)
    {
        return Environment.Relocation
            && relocation?.Active == true
            && ReferenceEquals(coverContact, enemy)
            && Eligible(enemy, true, ThrowingRelocationGrenade);
    }

    internal string SelectCoverAction(Enemy e)
    {
        if (!Eligible(e) || e.LastKnownPosition == null || !Environment.Relocation && !Environment.CoverFeints)
        {
            EndCover("scope-ended");
            return null;
        }
        if (coverContact != null && coverContact != e)
        {
            EndCover("contact-replaced");
        }
        relocation ??= new(repositionCooldown);
        if (OwnsCoverAction)
        {
            return relocation.Active ? "M13" : "M14";
        }
        if (e.IsVisible || Now < nextCoverRoll)
        {
            return null;
        }
        nextCoverRoll = Now + .5f;
        coverContact = e;
        CoverFrame(e);
        if (Environment.Relocation && relocation.Begin(relocationFrame, Relocate, Draw))
        {
            coverProbes = default;
            StartRelocationSearch();
            sampledRelocationThrow = false;
            releasedGrenade = null;
            relocationItem = null;
            return "M13";
        }
        feint ??= new(repositionCooldown);
        if (Environment.CoverFeints && feint.Begin(feintFrame, Feint, Draw))
        {
            coverProbes = default;
            feintCandidate = 0;
            return "M14";
        }
        return null;
    }

    private void CoverFrame(Enemy e)
    {
        var known = e.LastKnownPosition ?? bot.Position;
        bool outdoor = !(bot.Memory.Location.IsIndoors || bot.Player.Environment == EnvironmentType.Indoor);
        bool protectedHere = bot.Cover.CoverInUse?.BotInThisCover == true;
        bool hurt = bot.Memory.Health.HealthStatus != ETagStatus.Healthy;
        bool support = false;
        if (bot.Squad?.Members != null)
        {
            foreach (var mate in bot.Squad.Members.Values)
            {
                if (
                    mate != null
                    && mate != bot
                    && !mate.IsDead
                    && mate.GoalEnemy is { } contact
                    && CoverFeintPolicy.MateEngaging(e.EnemyProfileId, contact.EnemyProfileId, contact.IsVisible, contact.TimeSinceSeen)
                )
                {
                    support = true;
                    break;
                }
            }
        }
        var r = relocationFrame;
        r.Now = Now;
        r.Target = r.Key = e.EnemyProfileId;
        r.Position = P(bot.Position);
        r.Known = P(known);
        r.ContactAge = e.TimeSinceLastKnownUpdated;
        r.SightAge = e.TimeSinceSeen;
        r.Distance = (known - bot.Position).magnitude;
        r.Speed = Speed;
        r.Outdoor = outdoor;
        r.InCover = protectedHere;
        r.Visible = e.IsVisible;
        r.Hurt = hurt;
        r.MatesEngaging = support;
        r.HandsReady = HandsFree;
        r.HealthyPusher = !hurt && bot.Info.Personality.CachedName() is "Chad" or "GigaChad" or "Wreckless";
        r.Source =
            e.Seen ? "personal-vision"
            : e.Heard ? "personal-hearing"
            : "";
        var weapon = e.EnemyPlayerComponent?.Equipment?.CurrentWeaponInfo;
        r.LongWeapon = weapon != null && (weapon.HasOptic || weapon.WeaponClass.CachedName() is "marksmanRifle" or "sniperRifle");
        var active = bot.Mover.ActivePath;
        var requested = bot.Mover.FindTacticalRoute(relocationRoute);
        r.Route = RelocationRoute.AwaitingPath;
        if (relocationRoute != null)
        {
            bool running = active?.Status is EBotMoveStatus.Moving or EBotMoveStatus.DoorInteraction or EBotMoveStatus.Paused;
            r.Route = relocation.ClassifyRoute(
                null,
                running ? P(active.Destination) : null,
                requested?.Status == EBotMoveStatus.ReadyToMove ? P(requested.Destination) : null,
                running && ReferenceEquals(active.NavMeshPath, relocationRoute)
            );
            relocationMoveStarted |= r.Route == RelocationRoute.ToSelectedCover;
        }
        r.NativeMoveStarted = relocationMoveStarted;
        var f = feintFrame;
        f.Now = Now;
        f.Target = f.Key = e.EnemyProfileId;
        f.Age = r.ContactAge;
        f.SightAge = r.SightAge;
        f.Distance = r.Distance;
        f.Fire = e.Status.ShotAtMe ? e.Status.TimeLastShotAtMe : -1;
        f.Heard = e.KnownPlaces.LastHeardPlace is { } heard ? Now - heard.TimeSincePositionUpdated : -1;
        f.Speed = Speed;
        f.AmmoRatio = SAINBotSuppressClass.CalcAmmoRatio(bot.BotOwner, out _);
        f.Position = r.Position;
        f.Known = r.Known;
        f.Outdoor = outdoor;
        f.Cover = protectedHere;
        f.Ready = HandsFree;
        f.Healthy = !hurt;
        f.Bold = bot.Info.Personality.CachedName() is "Chad" or "GigaChad" or "Wreckless";
        f.Visible = e.IsVisible;
        f.Coming = heardApproach(e);
        f.Mates = support;
        f.Grounded = Ground;
        f.RouteValid = r.Route != RelocationRoute.Replaced;
        var feintThreat = feint?.Active == true ? V(feint.Known) : known;
        f.Protected = Physics.Linecast(feintThreat + Vector3.up * 1.3f, bot.Transform.EyePosition, Mask);
        f.Exposed = !f.Protected;
        f.MagazineAudible = r.Distance <= 30;
        f.AtGoal = feint?.Active == true && feint.AtHorizontalGoal(Flat(bot.Position - V(feint.Goal)).sqrMagnitude, f.Protected);
    }

    private bool heardApproach(Enemy e)
    {
        return e.KnownPlaces.LastHeardPlace is { } heard
            && heard.TimeSincePositionUpdated < 3
            && (heard.Position - bot.Position).sqrMagnitude < (e.LastKnownPosition.GetValueOrDefault() - bot.Position).sqrMagnitude;
    }

    internal bool TickCover(Enemy e)
    {
        if (!OwnsCoverAction)
        {
            return false;
        }
        if (!ReferenceEquals(coverContact, e) || (relocation?.Active == true ? !CanContinueRelocation(e) : !Eligible(e)))
        {
            EndCover("contact-or-priority-changed");
            return false;
        }
        CoverFrame(e);
        if (relocation.Active)
        {
            var r = relocationFrame;
            relocation.NativeAccepted(true);
            if (!relocation.Observe(r, Relocate))
            {
                if (relocation.Trace.Reason == "relocate-hold-complete")
                {
                    Report("M13", "hold completed");
                }
                EndCover("relocation-ended");
                return false;
            }
            if (relocation.Trace.State == "planning")
            {
                int attempts = coverProbes.Take(Time.timeAsDouble);
                for (int i = 0; i < attempts && relocation.Active && relocation.Trace.State == "planning"; i++)
                {
                    TickRelocationSearch();
                }
                return relocation.Active;
            }
            if (!sampledRelocationThrow && relocation.Trace.State == "ready")
            {
                if (!TryRelocationSurface(V(relocation.Goal), V(relocation.Known), out _))
                {
                    EndCover("relocate-cover-lost");
                    return false;
                }
                sampledRelocationThrow = true;
                if (Relocate.Grenade && r.Distance > 8 && r.Distance < 45 && bot.BotOwner.WeaponManager.Grenades.grenade is { } item)
                {
                    relocationItem = item.Id.ToString();
                    bool thrown = bot.Grenade.GrenadeThrowDecider.TryPreparedRelocation(e, V(relocation.Goal), out expectedBlast);
                    relocation.Throw(thrown, Now, thrown ? "native-accepted" : "no-safe-prepared-throw");
                    if (!thrown)
                    {
                        relocationItem = null;
                    }
                    else if (releasedGrenade != null)
                    {
                        relocation.Projectile(Now);
                    }
                }
            }
            if (relocationItem != null)
            {
                var blast = expectedBlast;
                if (releasedGrenade != null && releasedGrenade.TryGetTarget(out var projectile) && projectile != null)
                {
                    blast = projectile.transform.position;
                }
                if ((V(relocation.Goal) - blast).sqrMagnitude <= 36f || (bot.Position - blast).sqrMagnitude <= 36f)
                {
                    EndCover("unsafe-new-route");
                    return false;
                }
            }
            if (relocation.CanMove(r) && HandsFree)
            {
                relocation.MoveRequested(Now, r.Position);
            }
            if (bot.Mover.FindTacticalRoute(relocationRoute) == null && relocation.TryBeginMoveOrder(Now, r.Route))
            {
                if (!bot.Mover.CanGoToPoint(V(relocation.Goal), out var path, true) || !bot.Mover.WalkToPointByWay(path, true, .15f, false))
                {
                    EndCover("route-refused");
                    return false;
                }
                relocationRoute = path;
                Report("M13", "moving to new cover");
            }
            if (relocation.Holding)
            {
                bot.Mover.CancelTacticalRoute(relocationRoute);
                relocationRoute = null;
                bot.Mover.SetTargetPose(.8f);
                ownsRelocationPose = true;
                if (!relocation.Trace.HoldApplied)
                {
                    if (relocation.Trace.Arrived)
                    {
                        bot.Cover.HoldRelocationPoint(relocationCover);
                    }
                    relocation.Trace.HoldApplied = true;
                    Report("M13", "holding new cover");
                }
            }
            return true;
        }
        var f = feintFrame;
        feint.Accepted(true, Now);
        if (!feint.Observe(f, Feint))
        {
            EndCover("feint-ended");
            return false;
        }
        bool magazine = feint.Trace.Kind == "magazine";
        if (feint.Trace.State == "planning")
        {
            if (magazine)
            {
                feint.Plan(f.Position, Now);
            }
            else
            {
                int attempts = coverProbes.Take(Time.timeAsDouble);
                for (int i = 0; i < attempts; i++)
                {
                    if (TryPlanFeintPoint())
                    {
                        break;
                    }
                    if (feintCandidate >= CoverFeintPolicy.PeekCandidates)
                    {
                        feint.NoPeekPoint(f, Feint);
                        break;
                    }
                }
            }
        }
        if (feint.Trace.State == "mag-pending" && !feint.Trace.MagazineRequested)
        {
            if (bot.Player.HandsController is Player.FirearmController gun)
            {
                feint.RequestMagazineCheck(e.VisiblePathPoint is Vector3 visiblePoint ? P(visiblePoint) : null);
                bool accepted = gun.CheckAmmo();
                feint.MagazineResult(accepted, IsChecking(gun), f, Feint);
                if (accepted)
                {
                    Report("M14", "magazine check");
                }
            }
            else
            {
                feint.NoFirearm(f, Feint);
            }
        }
        if (magazine && bot.Player.HandsController is Player.FirearmController fc)
        {
            feint.MagazineObserved(IsChecking(fc), HandsFree, Now);
        }
        if (
            feint.Trace.Episode != replayFeintEpisode
            && (
                magazine
                    ? feint.Trace.MagazineAccepted && feint.Trace.AnimationObserved
                    : feint.Trace.MovementObserved && feint.Trace.ExposedObserved
            )
        )
        {
            replayFeintEpisode = feint.Trace.Episode;
            bot.ReplayExecution("M14", magazine ? "magazine animation" : "peek exposed");
        }
        if (feint.OppositePeekProbe is { } opposite)
        {
            bool usable =
                NavMesh.SamplePosition(V(opposite), out var spot, .6f, NavMesh.AllAreas)
                && DoorPanelClearance.IsClear(spot.position)
                && !Physics.Linecast(spot.position + Vector3.up * 1.4f, V(feint.Known) + Vector3.up * 1.3f, Mask);
            feint.ResolveOppositePeek(usable ? P(spot.position) : null, Now);
        }
        if (feint.TargetPeekPose is float pose)
        {
            bot.Mover.SetTargetPose(pose);
            feint.Trace.AppliedPeekPose = pose;
        }
        if (feint.MoveOrderDue(Now) && !f.AtGoal && !feint.WaitingForReturnLanding(f))
        {
            bool sprint = feint.SprintPeekLeg;
            // After a hop out, request the return path from the landing position.
            Vector3 pos = V(feint.Goal);
            NavMeshPath path = null;
            bool accepted =
                DoorPanelClearance.IsClear(pos)
                && bot.Mover.CanGoToPoint(pos, out path, true)
                && (
                    sprint
                        ? bot.Mover.RunToPointByWay(path, true, feint.NativeArrivalDistance, ESprintUrgency.High, false)
                        : bot.Mover.WalkToPointByWay(path, true, feint.NativeArrivalDistance, false)
                );
            feint.MoveResult(Now, accepted);
            if (accepted)
            {
                feintRoute = path;
                if (!sprint)
                {
                    feintSpeedBefore ??= bot.PlayerComponent.CharacterController.TargetMoveSpeed;
                    bot.Mover.SetTargetMoveSpeed(1f);
                }
                Report("M14", feint.Trace.State);
            }
        }
        if (!feint.Moving && !feint.WantsRoute)
        {
            StopFeintRoute();
        }
        if (feint.PeekJumpKind(Now, Feint) is { } kind && Speed >= 1.2f)
        {
            feint.JumpResult(TryJump("M14", kind, V(feint.Goal), 1.2f));
        }
        if (!feint.Active)
        {
            EndCover("feint-ended");
        }
        return feint.Active;
    }

    private static bool IsChecking(Player.FirearmController gun)
    {
        return gun.CurrentHandsOperation is Player.FirearmController.UtilityOperation op
            && op._utilityOperationType == Player.FirearmController.UtilityOperation.EUtilityType.CheckMagazine;
    }

    private bool TryPlanFeintPoint()
    {
        if (feintCandidate >= CoverFeintPolicy.PeekCandidates)
        {
            return false;
        }
        if (feintCandidate == 0)
        {
            firstFeintSide = Draw() < .5 ? 1 : -1;
        }
        var (lateral, advance) = CoverFeintPolicy.PeekOffset(feintCandidate++, firstFeintSide);
        Vector3 home = V(feint.Home);
        Vector3 forward = Flat(V(feint.Known) - home).normalized;
        Vector3 side = Vector3.Cross(Vector3.up, forward);
        if (
            !NavMesh.SamplePosition(home + side * lateral + forward * advance, out var spot, .6f, NavMesh.AllAreas)
            || !DoorPanelClearance.IsClear(spot.position)
            || NavMesh.Raycast(bot.Transform.NavData.Position, spot.position, out _, NavMesh.AllAreas)
        )
        {
            return false;
        }
        Vector3 eye = spot.position + Vector3.up * 1.4f;
        Vector3 aim = V(feint.Known) + Vector3.up * 1.3f;
        return !Physics.Linecast(eye, aim, Mask) && feint.Plan(P(spot.position), Now);
    }

    private void StopFeintRoute()
    {
        bot.Mover.CancelTacticalRoute(feintRoute);
        feintRoute = null;
    }

    internal void EndCover(string why)
    {
        if (relocation?.Active == true)
        {
            relocation.End(why, Now);
        }
        bot.Mover.CancelTacticalRoute(relocationRoute);
        relocationRoute = null;
        relocationMoveStarted = false;
        relocationCover = null;
        if (ownsRelocationPose)
        {
            if (Mathf.Abs(bot.Mover.Pose.PoseValue.TargetValue - .8f) < .01f)
            {
                bot.Mover.SetTargetPose(1f);
            }
            ownsRelocationPose = false;
        }
        if (feint?.Active == true)
        {
            feint.End(why, Now);
        }
        StopFeintRoute();
        if (feint?.Trace?.AppliedPeekPose is float applied)
        {
            if (CoverFeintPolicy.StillOwnsLoweredPose(applied, bot.Mover.Pose.PoseValue.TargetValue))
            {
                bot.Mover.SetTargetPose(1f);
            }
            feint.Trace.AppliedPeekPose = null;
        }
        if (feintSpeedBefore is float speed && Mathf.Abs(bot.PlayerComponent.CharacterController.TargetMoveSpeed - 1f) < .001f)
        {
            bot.Mover.SetTargetMoveSpeed(speed);
        }
        feintSpeedBefore = null;
        coverContact = null;
        relocationItem = null;
        releasedGrenade = null;
    }
}
