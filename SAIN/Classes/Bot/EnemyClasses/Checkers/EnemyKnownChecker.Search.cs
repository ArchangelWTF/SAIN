using EFT;
using SAIN.Classes.Bot.Search;
using SAIN.Layers.Combat.Solo;
using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes;
using UnityEngine.AI;
using Vector3 = System.Numerics.Vector3;

namespace SAIN.Components.BotComponentSpace.Classes.EnemyClasses;

public partial class EnemyKnownChecker
{
    private CoverCircuit _circuit;
    private TacticalContactWatch _emptyRetreat;
    private TacticalContactWatch _unstarted;
    private TacticalContactWatch _staleCover;
    private TacticalContactWatch _distantHold;
    private TacticalContactWatch _passiveHold;
    private TacticalContactWatch _refusedHold;

    public string LastSearchRelease { get; private set; }

    private float? _releasedScavEvidence;
    private float? _releasedPmcEvidence;
    private float _unsuitableSince = -1f;

    private void ClearSearchWatch()
    {
        _distantHold.Clear();
        _passiveHold.Clear();
        _emptyRetreat.Clear();
        _refusedHold.Clear();
        _circuit = default;
        _unstarted.Clear();
        _staleCover.Clear();
    }

    private string CheckTacticalSearch(float now)
    {
        var b = Enemy.Bot;
        var cfg = SAINPlugin.LoadedPreset.GlobalSettings.General.TacticalSearch;
        var place = Enemy.KnownPlaces.LastKnownPlace;
        if (Enemy.IsScavMarksman)
        {
            // Give W05 a chance to change slots before handing back an unproductive contact.
            var postManager = b.BotOwner.WeaponManager;
            bool postDanger =
                b.BotOwner.Memory.IsUnderFire || b.Suppression.IsSuppressed || Enemy.Status.ShotAtMeRecently || Enemy.Status.ShotMeRecently;
            if (!postDanger && b.Decision.EnemyDecisions.PostUnreachable(Enemy))
            {
                return "marksman-post-unreachable";
            }

            if (
                MarksmanRules.Defer(
                    ref _unsuitableSince,
                    now,
                    Enemy.UnsuitedForPost(),
                    postDanger,
                    postManager?.Selector?.IsChanging == true || postManager?.Reload?.Reloading == true
                )
            )
            {
                return "marksman-out-of-range";
            }
        }

        // A cached moving flag can survive an abandoned route. Observe the actual
        // displacement while the same, unrefreshed contact owns the decision.
        if (b.Info.Profile.WildSpawnType == WildSpawnType.assault && !b.Info.Profile.IsPlayerScav)
        {
            float evidence = Enemy.KnownPlaces.TimeLastKnownUpdated;
            bool danger =
                place == null
                || Enemy.IsVisible
                || Enemy.InLineOfSight
                || b.BotOwner.Memory.IsUnderFire
                || b.Suppression.IsSuppressed
                || b.Medical.TimeSinceShot < 5f
                || b.BotOwner.ShootData.Shooting
                || Enemy.Status.ShotAtMeRecently
                || Enemy.Status.ShotMeRecently;
            if (!danger && _releasedScavEvidence == evidence)
            {
                return "scav-contact-exhausted";
            }

            _releasedScavEvidence = null;
            bool searching = b.Decision.CurrentCombatDecision == ECombatDecision.Search;
            bool retreat = b.Decision.CurrentCombatDecision == ECombatDecision.Retreat;
            if (
                danger
                || !ReferenceEquals(b.GoalEnemy, Enemy)
                || !b.SAINLayersActive
                || !searching && !retreat && b.Decision.CurrentCombatDecision != ECombatDecision.SeekCover
                || b.Decision.CurrentSelfDecision != ESelfActionType.None
                || b.Decision.CurrentSquadDecision != ESquadDecision.None
                || b.Aim.AimStatus != AimStatus.NoTarget
                || b.ManualShoot.Reason != EShootReason.None
                || b.DoorTactic?.Active == true
                || searching && b.Search.CurrentState == ESearchMove.Wait
            )
            {
                _distantHold.Clear();
                _emptyRetreat.Clear();
                return null;
            }

            float range = Enemy.KnownPlaces.BotDistanceFromLastKnown;
            if (retreat)
            {
                _distantHold.Clear();
                // Regular Scavs cannot request a tactical withdrawal. Only retire a
                // stale contact when the gun is still dry and both hands are idle.
                if (
                    range is not (>= 15f and < float.MaxValue)
                    || b.Search.SearchActive
                    || b.BotOwner.Medecine.Using
                    || b.BotOwner.WeaponManager is not { HaveBullets: false, Reload.Reloading: false, Selector.IsChanging: false }
                    || b.Player.HandsController is not Player.FirearmController gun
                    || gun.IsInReloadOperation()
                    || gun.IsHandsProcessing()
                    || gun.IsInInteractionStrictCheck()
                    || OtherThreat(includeLineOfSight: true)
                )
                {
                    _emptyRetreat.Clear();
                    return null;
                }

                float stalled = _emptyRetreat.Observe(
                    Enemy,
                    now,
                    evidence,
                    new Vector3(b.Position.x, b.Position.y, b.Position.z),
                    new Vector3(place.Position.x, place.Position.y, place.Position.z),
                    1.5f,
                    true
                );
                // Preserve the usual Scav cover window. Inside that radius,
                // use the longer quiet and stationary periods for passive cover.
                float quiet = now - evidence;
                if (
                    float.IsFinite(quiet)
                    && (TacticalContactWatch.ScavRelease(false, Enemy.Seen, range, quiet, stalled) != null || quiet >= 90f && stalled >= 60f)
                )
                {
                    _releasedScavEvidence = evidence;
                    _emptyRetreat.Clear();
                    GameWorldComponent.Instance?.TacticalJournal.Record(b, "scav-retreat", "released", "empty-weapon", quiet, Enemy.EnemyProfileId);
                    return "scav-empty-retreat-stalled";
                }

                return null;
            }

            _emptyRetreat.Clear();
            float still = _distantHold.Observe(
                Enemy,
                now,
                evidence,
                new Vector3(b.Position.x, b.Position.y, b.Position.z),
                new Vector3(place.Position.x, place.Position.y, place.Position.z),
                1f,
                true
            );
            string release = TacticalContactWatch.ScavRelease(searching, Enemy.Seen, range, now - evidence, still);
            if (release != null)
            {
                _releasedScavEvidence = evidence;
            }

            return release;
        }

        if (place == null || !cfg.ForgetEmptySearch || !TacticalRoleScope.Supports(b, Enemy.EnemyPlayer) || !TacticalIntegration.Allows(b))
        {
            ClearSearchWatch();
            return null;
        }

        float stamp = Enemy.KnownPlaces.TimeLastKnownUpdated;
        float silence = now - stamp;
        bool visited = place.HasArrivedPersonal || place.HasArrivedSquad;
        string reason = TacticalContactWatch.ForgetReason(Enemy.IsVisible, visited, silence, cfg.ForgetAfterSilence, 0f);
        bool freeze = b.Decision.CurrentCombatDecision == ECombatDecision.Freeze;
        bool owned = b.Decision.EnemyDecisions.TacticalDecisionOwnsMovement;
        bool playerScav = b.Info.Profile.IsPlayerScav && b.Info.Profile.WildSpawnType == WildSpawnType.assault;

        bool Threatened()
        {
            return Enemy.IsVisible
                || Enemy.InLineOfSight
                || Enemy.Status.ShotAtMeRecently
                || Enemy.Status.ShotMeRecently
                || b.BotOwner.Memory.IsUnderFire
                || b.Suppression.IsSuppressed
                || b.BotOwner.ShootData.Shooting
                || b.Medical.TimeSinceShot < 5f;
        }

        if (_releasedPmcEvidence.HasValue)
        {
            if (_releasedPmcEvidence == stamp && !Threatened())
            {
                return playerScav ? "player-scav-contact-exhausted" : "pmc-contact-exhausted";
            }

            _releasedPmcEvidence = null;
        }

        // A bot with no usable selection can have no move order to recover.
        // Look at physical progress even when an abandoned path still says Moving.
        bool dry =
            b.Decision.CurrentCombatDecision == ECombatDecision.Retreat
            && b.BotOwner.WeaponManager is { HaveBullets: false } manager
            && !manager.Reload.Reloading
            && manager.Selector?.IsChanging != true;
        bool distantCover =
            b.Decision.CurrentCombatDecision == ECombatDecision.SeekCover
            && silence >= System.Math.Max(60f, cfg.ForgetAfterSilence)
            && Enemy.KnownPlaces.BotDistanceFromLastKnown >= 120f;
        if (
            (dry || distantCover)
            && b.Info.Profile.IsPMC
            && b.SAINLayersActive
            && ReferenceEquals(b.GoalEnemy, Enemy)
            && b.Decision.CurrentSelfDecision == ESelfActionType.None
            && b.Decision.CurrentSquadDecision == ESquadDecision.None
            && b.DoorTactic?.Active != true
            && !b.Search.SearchActive
            && b.ManualShoot.Reason == EShootReason.None
            && !Threatened()
            && !b.BotOwner.Medecine.Using
            && !b.BotOwner.WeaponManager.Reload.Reloading
            && Enemy.KnownPlaces.BotDistanceFromLastKnown is >= 15f and < float.MaxValue
        )
        {
            // An unobserved, remote contact must not hold up surgery through
            // several minutes of changing covers (AbsenseG on Streets).
            float stationaryFor = _emptyRetreat.Observe(
                Enemy,
                now,
                stamp,
                new Vector3(b.Position.x, b.Position.y, b.Position.z),
                new Vector3(place.Position.x, place.Position.y, place.Position.z),
                1.5f,
                dry
            );
            if ((distantCover && !owned || dry && stationaryFor >= 12f && silence >= 12f) && !OtherThreat())
            {
                _releasedPmcEvidence = stamp;
                ClearSearchWatch();
                return dry ? "pmc-empty-retreat-stalled" : "pmc-remote-cover-expired";
            }
        }
        else
        {
            _emptyRetreat.Clear();
        }

        bool OtherThreat(bool includeLineOfSight = false)
        {
            foreach (var other in b.EnemyController.KnownEnemies)
            {
                if (
                    other?.Status != null
                    && (other.Status.ShotAtMeRecently || other.Status.ShotMeRecently || other.IsVisible || includeLineOfSight && other.InLineOfSight)
                )
                {
                    return true;
                }
            }

            return false;
        }

        if (
            reason != null
            || Enemy.IsVisible
            || !ReferenceEquals(b.GoalEnemy, Enemy)
            || (!b.Info.Profile.IsPMC && !playerScav)
            || playerScav && (
                b.Decision.CurrentCombatDecision != ECombatDecision.SeekCover
                || b.BotOwner.Medecine.Using
                || b.BotOwner.WeaponManager.Reload.Reloading
                || b.BotOwner.WeaponManager.Selector?.IsChanging == true
            )
            || !b.SAINLayersActive
            || b.Decision.CurrentSelfDecision != ESelfActionType.None
            || b.Decision.CurrentSquadDecision != ESquadDecision.None
            || b.Aim.AimStatus != AimStatus.NoTarget
            || b.Suppression.IsSuppressed
            || b.ManualShoot.Reason != EShootReason.None
            || b.BotOwner.ShootData.Shooting
            || b.BotOwner.Memory.IsUnderFire
            || b.Medical.TimeSinceShot < 5f
            || b.DoorTactic?.Active == true
            || owned && !freeze
        )
        {
            ClearSearchWatch();
            return reason;
        }

        if (playerScav)
        {
            // A Rat can decline both options while waiting out its search delay.
            // Native cover promotes a reached destination to CoverInUse. Require
            // an outstanding move before treating the refusals as a stall.
            var status = b.Mover.ActivePath?.Status;
            if (
                b.Cover.CoverInUse != null
                || status is EBotMoveStatus.Paused or EBotMoveStatus.DoorInteraction
                || (b.Cover.CoverPoint_MovingTo == null && status != EBotMoveStatus.Moving)
            )
            {
                _refusedHold.Clear();
                return null;
            }
        }

        foreach (var other in b.EnemyController.KnownEnemies)
        {
            if (other?.Status != null && (other.Status.ShotAtMeRecently || other.Status.ShotMeRecently
                || playerScav && (other.IsVisible || other.InLineOfSight)))
            {
                ClearSearchWatch();
                return null;
            }
        }

        var position = new Vector3(b.Position.x, b.Position.y, b.Position.z);
        var point = new Vector3(place.Position.x, place.Position.y, place.Position.z);
        // A brief hold can interrupt a failed search without refreshing the contact.
        // Count that time, but only release during the unowned native cover fallback.
        bool fallback =
            !owned
            && b.Decision.CurrentCombatDecision == ECombatDecision.SeekCover
            && b.Decision.EnemyDecisions.IsNativeFallbackFor(Enemy, now);
        bool refused = b.Decision.EnemyDecisions.AllSearchRoutesRefused(Enemy, stamp);
        float rangeToContact = Enemy.KnownPlaces.BotDistanceFromLastKnown;
        // Streets: Bili_Ling covered 410 m while circling within 38 m. A
        // complete route to an old position is not evidence of progress.
        if (
            playerScav
            || !fallback
            || visited
            || Threatened()
            || !float.IsFinite(rangeToContact)
            || rangeToContact <= System.Math.Max(45f, cfg.AmbushRadius)
            || b.Search.SearchActive
            || b.Search.CurrentState == ESearchMove.Wait
        )
        {
            _circuit = default;
        }
        else if (_circuit.Repeating(now, stamp, position, point))
        {
            _releasedPmcEvidence = stamp;
            ClearSearchWatch();
            return "pmc-stale-cover-circuit";
        }

        bool quietContact =
            !visited
            && !Threatened()
            && float.IsFinite(rangeToContact)
            && rangeToContact is >= 15f and < float.MaxValue
            && !b.Search.SearchActive
            && b.Search.CurrentState != ESearchMove.Wait;
        // An old path can still report Moving while every new search and flank fails.
        // Require continuous refusal and measure displacement independently of the mover.
        float denied = _refusedHold.Observe(
            Enemy,
            now,
            stamp,
            position,
            point,
            1.5f,
            quietContact && (fallback || freeze) && refused && b.Decision.EnemyDecisions.RecentRouteRefusal(now)
        );
        if (fallback && denied >= 15f && silence >= System.Math.Max(15f, cfg.ForgetAfterSilence))
        {
            _releasedPmcEvidence = stamp;
            ClearSearchWatch();
            return playerScav ? "player-scav-refused-cover-idle" : "pmc-refused-cover-idle";
        }

        // Player Scavs share the hidden-contact planner, but must keep their
        // deliberate ambushes and searches when both routes have not failed.
        if (playerScav)
        {
            return null;
        }

        bool reachable = Enemy.Path.PathToEnemyStatus == NavMeshPathStatus.PathComplete;
        bool passive =
            (freeze || fallback)
            && quietContact
            && (refused || !reachable)
            && b.Mover.ActivePath?.Status is null or EBotMoveStatus.None or EBotMoveStatus.Complete;
        float stationary = _passiveHold.Observe(Enemy, now, stamp, position, point, 1.5f, passive);
        if (fallback && stationary >= 60f && silence >= 90f)
        {
            _releasedPmcEvidence = stamp;
            ClearSearchWatch();
            return "pmc-stale-cover-no-progress";
        }

        if (freeze)
        {
            _unstarted.Clear();
            _staleCover.Clear();
            return null;
        }

        bool idle =
            !visited
            && reachable
            && b.Decision.CurrentCombatDecision == ECombatDecision.Search
            && b.Search.SearchActive
            && b.Search.CurrentState == ESearchMove.None
            && ReferenceEquals(b.Search.SearchTarget, Enemy)
            && ReferenceEquals(b.Search.PathFinder.TargetPlace, place)
            && b.Mover.ActivePath?.Status is null or EBotMoveStatus.None or EBotMoveStatus.Complete
            && b.CurrentAction is SearchAction;
        float duration = _unstarted.Observe(Enemy, now, stamp, position, point, 1f, idle);
        reason = TacticalContactWatch.ForgetReason(false, visited, silence, cfg.ForgetAfterSilence, duration);
        if (reason != null)
        {
            ClearSearchWatch();
            return reason;
        }

        bool inCover = b.Cover.CoverInUse?.BotInThisCover == true;
        float knownDistance = Enemy.KnownPlaces.BotDistanceFromLastKnown;
        float ambushRadius = cfg.AmbushRadius;
        bool cover =
            b.Decision.CurrentCombatDecision == ECombatDecision.SeekCover
            && !b.Mover.Moving
            && b.Mover.ActivePath == null
            && b.Search.PathFinder.TargetPlace == null
            && (!reachable || knownDistance > ambushRadius && !inCover)
            && !(inCover && knownDistance <= ambushRadius);
        float wait = reachable ? 90f : 45f;
        duration = _staleCover.Observe(Enemy, now, stamp, position, point, .5f, cover && fallback && (!reachable || refused));
        if (duration >= wait && silence >= wait)
        {
            ClearSearchWatch();
            return reachable ? "refused-stale-seek-cover" : "unreachable-stale-seek-cover";
        }

        return null;
    }
}
