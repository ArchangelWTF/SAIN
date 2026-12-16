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
    private int _replayFeintEpisode = -1;
    private readonly RepositionCooldown _repositionCooldown = new();
    private OutdoorRelocation _relocation;
    private CoverFeintPolicy _feint;
    private readonly RelocationFrame _relocationFrame = new();
    private readonly CoverFeintFrame _feintFrame = new();
    private static readonly OutdoorRelocationConfig _relocateConfig = new();
    private static readonly CoverFeintConfig _feintConfig = new();
    private float _nextCoverRoll;
    private CandidateProbeClock _coverProbes;
    private Enemy _coverContact;
    private string _relocationItem;
    private WeakReference<Grenade> _releasedGrenade;
    private bool _sampledRelocationThrow;
    private Vector3 _expectedBlast;

    internal void ProjectileReleased(Grenade grenade)
    {
        if (_relocationItem == null || grenade?.WeaponSource?.Id.ToString() != _relocationItem)
        {
            return;
        }
        _releasedGrenade = new WeakReference<Grenade>(grenade);
        _relocation.Projectile(Now);
    }

    internal bool OwnsCoverAction
    {
        get { return _relocation?.Active == true || _feint?.Active == true; }
    }

    private float? _feintSpeedBefore;
    private NavMeshPath _feintRoute;

    internal Vector3? CoverLookPoint
    {
        get
        {
            return _relocation?.Holding == true ? V(_relocation.Known) + Vector3.up * 1.3f
                : _feint?.Active == true ? V(_feint.LookPoint) + Vector3.up * 1.3f
                : null;
        }
    }

    private bool _ownsRelocationPose;
    private bool _relocationMoveStarted;
    private NavMeshPath _relocationRoute;
    private int _feintCandidate;
    private int _firstFeintSide;

    internal bool FeintPullBack(Enemy enemy)
    {
        return Environment.CoverFeints && Eligible(enemy) && _feint?.Trace?.Target == enemy.EnemyProfileId && _feint.ShouldPullBack(Now);
    }

    internal void RememberIncoming(Enemy e)
    {
        if (!Environment.Relocation || e == null || !e.EnemyKnown || !e.Seen && !e.Status.ShotMe && !e.Status.ShotAtMe)
        {
            return;
        }
        _relocation ??= new(_repositionCooldown);
        _relocation.History.Observe(e.EnemyProfileId, e.Status.ShotMe || e.Status.ShotAtMe, e.Seen, e.TimeSinceSeen);
    }

    private bool ThrowingRelocationGrenade
    {
        get { return _relocation?.Trace?.State == "throwing" && bot.BotOwner.WeaponManager.Grenades.ThrowindNow; }
    }

    internal bool CanContinueRelocation(Enemy enemy)
    {
        return Environment.Relocation
            && _relocation?.Active == true
            && ReferenceEquals(_coverContact, enemy)
            && Eligible(enemy, true, ThrowingRelocationGrenade);
    }

    internal string SelectCoverAction(Enemy e)
    {
        if (!Eligible(e) || e.LastKnownPosition == null || !Environment.Relocation && !Environment.CoverFeints)
        {
            EndCover("scope-ended");
            return null;
        }
        if (_coverContact != null && _coverContact != e)
        {
            EndCover("contact-replaced");
        }
        _relocation ??= new(_repositionCooldown);
        if (OwnsCoverAction)
        {
            return _relocation.Active ? "M13" : "M14";
        }
        if (e.IsVisible || Now < _nextCoverRoll)
        {
            return null;
        }
        _nextCoverRoll = Now + .5f;
        _coverContact = e;
        CoverFrame(e);
        if (Environment.Relocation && _relocation.Begin(_relocationFrame, _relocateConfig, _draw))
        {
            _coverProbes = default;
            StartRelocationSearch();
            _sampledRelocationThrow = false;
            _releasedGrenade = null;
            _relocationItem = null;
            return "M13";
        }
        _feint ??= new(_repositionCooldown);
        if (Environment.CoverFeints && _feint.Begin(_feintFrame, _feintConfig, _draw))
        {
            _coverProbes = default;
            _feintCandidate = 0;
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
        var r = _relocationFrame;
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
        var requested = bot.Mover.FindTacticalRoute(_relocationRoute);
        r.Route = RelocationRoute.AwaitingPath;
        if (_relocationRoute != null)
        {
            bool running = active?.Status is EBotMoveStatus.Moving or EBotMoveStatus.DoorInteraction or EBotMoveStatus.Paused;
            r.Route = _relocation.ClassifyRoute(
                null,
                running ? P(active.Destination) : null,
                requested?.Status == EBotMoveStatus.ReadyToMove ? P(requested.Destination) : null,
                running && ReferenceEquals(active.NavMeshPath, _relocationRoute)
            );
            _relocationMoveStarted |= r.Route == RelocationRoute.ToSelectedCover;
        }
        r.NativeMoveStarted = _relocationMoveStarted;
        var f = _feintFrame;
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
        var feintThreat = _feint?.Active == true ? V(_feint.Known) : known;
        f.Protected = Physics.Linecast(feintThreat + Vector3.up * 1.3f, bot.Transform.EyePosition, Mask);
        f.Exposed = !f.Protected;
        f.MagazineAudible = r.Distance <= 30;
        f.AtGoal = _feint?.Active == true && _feint.AtHorizontalGoal(Flat(bot.Position - V(_feint.Goal)).sqrMagnitude, f.Protected);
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
        if (!ReferenceEquals(_coverContact, e) || (_relocation?.Active == true ? !CanContinueRelocation(e) : !Eligible(e)))
        {
            EndCover("contact-or-priority-changed");
            return false;
        }
        CoverFrame(e);
        if (_relocation.Active)
        {
            var r = _relocationFrame;
            _relocation.NativeAccepted(true);
            if (!_relocation.Observe(r, _relocateConfig))
            {
                if (_relocation.Trace.Reason == "relocate-hold-complete")
                {
                    Report("M13", "hold completed");
                }
                EndCover("relocation-ended");
                return false;
            }
            if (_relocation.Trace.State == "planning")
            {
                int attempts = _coverProbes.Take(Time.timeAsDouble);
                for (int i = 0; i < attempts && _relocation.Active && _relocation.Trace.State == "planning"; i++)
                {
                    TickRelocationSearch();
                }
                return _relocation.Active;
            }
            if (!_sampledRelocationThrow && _relocation.Trace.State == "ready")
            {
                if (!TryRelocationSurface(V(_relocation.Goal), V(_relocation.Known), out _))
                {
                    EndCover("relocate-cover-lost");
                    return false;
                }
                _sampledRelocationThrow = true;
                if (_relocateConfig.Grenade && r.Distance > 8 && r.Distance < 45 && bot.BotOwner.WeaponManager.Grenades.grenade is { } item)
                {
                    _relocationItem = item.Id.ToString();
                    bool thrown = bot.Grenade.GrenadeThrowDecider.TryPreparedRelocation(e, V(_relocation.Goal), out _expectedBlast);
                    _relocation.Throw(thrown, Now, thrown ? "native-accepted" : "no-safe-prepared-throw");
                    if (!thrown)
                    {
                        _relocationItem = null;
                    }
                    else if (_releasedGrenade != null)
                    {
                        _relocation.Projectile(Now);
                    }
                }
            }
            if (_relocationItem != null)
            {
                var blast = _expectedBlast;
                if (_releasedGrenade != null && _releasedGrenade.TryGetTarget(out var projectile) && projectile != null)
                {
                    blast = projectile.transform.position;
                }
                if ((V(_relocation.Goal) - blast).sqrMagnitude <= 36f || (bot.Position - blast).sqrMagnitude <= 36f)
                {
                    EndCover("unsafe-new-route");
                    return false;
                }
            }
            if (_relocation.CanMove(r) && HandsFree)
            {
                _relocation.MoveRequested(Now, r.Position);
            }
            if (bot.Mover.FindTacticalRoute(_relocationRoute) == null && _relocation.TryBeginMoveOrder(Now, r.Route))
            {
                if (
                    !bot.Mover.CanGoToPoint(V(_relocation.Goal), out var path, true) || !bot.Mover.WalkToPointByWay(path, true, .15f, false)
                )
                {
                    EndCover("route-refused");
                    return false;
                }
                _relocationRoute = path;
                Report("M13", "moving to new cover");
            }
            if (_relocation.Holding)
            {
                bot.Mover.CancelTacticalRoute(_relocationRoute);
                _relocationRoute = null;
                bot.Mover.SetTargetPose(.8f);
                _ownsRelocationPose = true;
                if (!_relocation.Trace.HoldApplied)
                {
                    if (_relocation.Trace.Arrived)
                    {
                        bot.Cover.HoldRelocationPoint(_relocationCover);
                    }
                    _relocation.Trace.HoldApplied = true;
                    Report("M13", "holding new cover");
                }
            }
            return true;
        }
        var f = _feintFrame;
        _feint.Accepted(true, Now);
        if (!_feint.Observe(f, _feintConfig))
        {
            EndCover("feint-ended");
            return false;
        }
        bool magazine = _feint.Trace.Kind == "magazine";
        if (_feint.Trace.State == "planning")
        {
            if (magazine)
            {
                _feint.Plan(f.Position, Now);
            }
            else
            {
                int attempts = _coverProbes.Take(Time.timeAsDouble);
                for (int i = 0; i < attempts; i++)
                {
                    if (TryPlanFeintPoint())
                    {
                        break;
                    }
                    if (_feintCandidate >= CoverFeintPolicy.PeekCandidates)
                    {
                        _feint.NoPeekPoint(f, _feintConfig);
                        break;
                    }
                }
            }
        }
        if (_feint.Trace.State == "mag-pending" && !_feint.Trace.MagazineRequested)
        {
            if (bot.Player.HandsController is Player.FirearmController gun)
            {
                _feint.RequestMagazineCheck(e.VisiblePathPoint is Vector3 visiblePoint ? P(visiblePoint) : null);
                bool accepted = gun.CheckAmmo();
                _feint.MagazineResult(accepted, IsChecking(gun), f, _feintConfig);
                if (accepted)
                {
                    Report("M14", "magazine check");
                }
            }
            else
            {
                _feint.NoFirearm(f, _feintConfig);
            }
        }
        if (magazine && bot.Player.HandsController is Player.FirearmController fc)
        {
            _feint.MagazineObserved(IsChecking(fc), HandsFree, Now);
        }
        if (
            _feint.Trace.Episode != _replayFeintEpisode
            && (
                magazine
                    ? _feint.Trace.MagazineAccepted && _feint.Trace.AnimationObserved
                    : _feint.Trace.MovementObserved && _feint.Trace.ExposedObserved
            )
        )
        {
            _replayFeintEpisode = _feint.Trace.Episode;
            bot.ReplayExecution("M14", magazine ? "magazine animation" : "peek exposed");
        }
        if (_feint.OppositePeekProbe is { } opposite)
        {
            bool usable =
                NavMesh.SamplePosition(V(opposite), out var spot, .6f, NavMesh.AllAreas)
                && DoorPanelClearance.IsClear(spot.position)
                && !Physics.Linecast(spot.position + Vector3.up * 1.4f, V(_feint.Known) + Vector3.up * 1.3f, Mask);
            _feint.ResolveOppositePeek(usable ? P(spot.position) : null, Now);
        }
        if (_feint.TargetPeekPose is float pose)
        {
            bot.Mover.SetTargetPose(pose);
            _feint.Trace.AppliedPeekPose = pose;
        }
        if (_feint.MoveOrderDue(Now) && !f.AtGoal && !_feint.WaitingForReturnLanding(f))
        {
            bool sprint = _feint.SprintPeekLeg;
            // After a hop out, request the return path from the landing position.
            Vector3 pos = V(_feint.Goal);
            NavMeshPath path = null;
            bool accepted =
                DoorPanelClearance.IsClear(pos)
                && bot.Mover.CanGoToPoint(pos, out path, true)
                && (
                    sprint
                        ? bot.Mover.RunToPointByWay(path, true, _feint.NativeArrivalDistance, ESprintUrgency.High, false)
                        : bot.Mover.WalkToPointByWay(path, true, _feint.NativeArrivalDistance, false)
                );
            _feint.MoveResult(Now, accepted);
            if (accepted)
            {
                _feintRoute = path;
                if (!sprint)
                {
                    _feintSpeedBefore ??= bot.PlayerComponent.CharacterController.TargetMoveSpeed;
                    bot.Mover.SetTargetMoveSpeed(1f);
                }
                Report("M14", _feint.Trace.State);
            }
        }
        if (!_feint.Moving && !_feint.WantsRoute)
        {
            StopFeintRoute();
        }
        if (_feint.PeekJumpKind(Now, _feintConfig) is { } kind && Speed >= 1.2f)
        {
            _feint.JumpResult(TryJump("M14", kind, V(_feint.Goal), 1.2f));
        }
        if (!_feint.Active)
        {
            EndCover("feint-ended");
        }
        return _feint.Active;
    }

    private static bool IsChecking(Player.FirearmController gun)
    {
        return gun.CurrentHandsOperation is Player.FirearmController.UtilityOperation op
            && op._utilityOperationType == Player.FirearmController.UtilityOperation.EUtilityType.CheckMagazine;
    }

    private bool TryPlanFeintPoint()
    {
        if (_feintCandidate >= CoverFeintPolicy.PeekCandidates)
        {
            return false;
        }
        if (_feintCandidate == 0)
        {
            _firstFeintSide = _draw() < .5 ? 1 : -1;
        }
        var (lateral, advance) = CoverFeintPolicy.PeekOffset(_feintCandidate++, _firstFeintSide);
        Vector3 home = V(_feint.Home);
        Vector3 forward = Flat(V(_feint.Known) - home).normalized;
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
        Vector3 aim = V(_feint.Known) + Vector3.up * 1.3f;
        return !Physics.Linecast(eye, aim, Mask) && _feint.Plan(P(spot.position), Now);
    }

    private void StopFeintRoute()
    {
        bot.Mover.CancelTacticalRoute(_feintRoute);
        _feintRoute = null;
    }

    internal void EndCover(string why)
    {
        if (_relocation?.Active == true)
        {
            _relocation.End(why, Now);
        }
        bot.Mover.CancelTacticalRoute(_relocationRoute);
        _relocationRoute = null;
        _relocationMoveStarted = false;
        _relocationCover = null;
        if (_ownsRelocationPose)
        {
            if (Mathf.Abs(bot.Mover.Pose.PoseValue.TargetValue - .8f) < .01f)
            {
                bot.Mover.SetTargetPose(1f);
            }
            _ownsRelocationPose = false;
        }
        if (_feint?.Active == true)
        {
            _feint.End(why, Now);
        }
        StopFeintRoute();
        if (_feint?.Trace?.AppliedPeekPose is float applied)
        {
            if (CoverFeintPolicy.StillOwnsLoweredPose(applied, bot.Mover.Pose.PoseValue.TargetValue))
            {
                bot.Mover.SetTargetPose(1f);
            }
            _feint.Trace.AppliedPeekPose = null;
        }
        if (_feintSpeedBefore is float speed && Mathf.Abs(bot.PlayerComponent.CharacterController.TargetMoveSpeed - 1f) < .001f)
        {
            bot.Mover.SetTargetMoveSpeed(speed);
        }
        _feintSpeedBefore = null;
        _coverContact = null;
        _relocationItem = null;
        _releasedGrenade = null;
    }
}
