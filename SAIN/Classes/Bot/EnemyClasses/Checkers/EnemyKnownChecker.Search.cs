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
    private TacticalContactWatch unstarted, staleCover, distantHold;
    public string LastSearchRelease { get; private set; }

    private void ClearSearchWatch()
    {
        distantHold.Clear();
        unstarted.Clear();
        staleCover.Clear();
    }

    private string CheckTacticalSearch(float now)
    {
        var b = Enemy.Bot;
        var cfg = SAINPlugin.LoadedPreset.GlobalSettings.General.TacticalSearch;
        var place = Enemy.KnownPlaces.LastKnownPlace;
        // Ordinary scavs do not use the PMC search tactics. A distant, stale contact
        // should not pin a stationary scav in an already occupied cover indefinitely.
        if (b.Info.Profile.WildSpawnType == WildSpawnType.assault && !b.Info.Profile.IsPlayerScav)
        {
            if (place == null || Enemy.IsVisible || Enemy.InLineOfSight || !ReferenceEquals(b.GoalEnemy, Enemy) ||
                !b.SAINLayersActive || b.Decision.CurrentCombatDecision != ECombatDecision.SeekCover ||
                b.Decision.CurrentSelfDecision != ESelfActionType.None || b.Decision.CurrentSquadDecision != ESquadDecision.None ||
                b.Mover.Moving || b.Cover.CoverInUse?.BotInThisCover != true || b.BotOwner.Memory.IsUnderFire ||
                b.Suppression.IsSuppressed || b.Medical.TimeSinceShot < 5f || b.BotOwner.ShootData.Shooting ||
                Enemy.Status.ShotAtMeRecently || Enemy.Status.ShotMeRecently || Enemy.KnownPlaces.BotDistanceFromLastKnown < 150f)
            {
                distantHold.Clear();
                return null;
            }
            float evidence = Enemy.KnownPlaces.TimeLastKnownUpdated;
            float still = distantHold.Observe(Enemy, now, evidence,
                new Vector3(b.Position.x, b.Position.y, b.Position.z),
                new Vector3(place.Position.x, place.Position.y, place.Position.z), 1f, true);
            return TacticalContactWatch.DistantHold(Enemy.KnownPlaces.BotDistanceFromLastKnown, now - evidence, still)
                ? "distant-stale-scav-cover" : null;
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
        if (reason != null || Enemy.IsVisible || !ReferenceEquals(b.GoalEnemy, Enemy) || !b.Info.Profile.IsPMC ||
            !b.SAINLayersActive || b.Decision.CurrentSelfDecision != ESelfActionType.None ||
            b.Decision.CurrentSquadDecision != ESquadDecision.None || b.Aim.AimStatus != AimStatus.NoTarget ||
            b.Suppression.IsSuppressed || b.ManualShoot.Reason != EShootReason.None ||
            b.BotOwner.ShootData.Shooting || b.BotOwner.Memory.IsUnderFire || b.Medical.TimeSinceShot < 5f ||
            b.DoorTactic?.Active == true || b.Decision.EnemyDecisions.TacticalDecisionOwnsMovement)
        {
            ClearSearchWatch();
            return reason;
        }
        foreach (var other in b.EnemyController.KnownEnemies)
            if (other?.Status != null && (other.Status.ShotAtMeRecently || other.Status.ShotMeRecently))
            {
                ClearSearchWatch();
                return null;
            }

        var position = new Vector3(b.Position.x, b.Position.y, b.Position.z);
        var point = new Vector3(place.Position.x, place.Position.y, place.Position.z);
        bool reachable = Enemy.Path.PathToEnemyStatus == NavMeshPathStatus.PathComplete;
        bool idle = !visited && reachable && b.Decision.CurrentCombatDecision == ECombatDecision.Search &&
            b.Search.SearchActive && b.Search.CurrentState == ESearchMove.None &&
            ReferenceEquals(b.Search.SearchTarget, Enemy) && ReferenceEquals(b.Search.PathFinder.TargetPlace, place) &&
            b.Mover.ActivePath?.Status is null or EBotMoveStatus.None or EBotMoveStatus.Complete &&
            b.CurrentAction is SearchAction;
        float duration = unstarted.Observe(Enemy, now, stamp, position, point, 1f, idle);
        reason = TacticalContactWatch.ForgetReason(false, visited, silence, cfg.ForgetAfterSilence, duration);
        if (reason != null) { ClearSearchWatch(); return reason; }

        bool inCover = b.Cover.CoverInUse?.BotInThisCover == true;
        float knownDistance = Enemy.KnownPlaces.BotDistanceFromLastKnown;
        float ambushRadius = cfg.AmbushRadius;
        bool cover = b.Decision.CurrentCombatDecision == ECombatDecision.SeekCover && !b.Mover.Moving && b.Mover.ActivePath == null &&
            b.Search.PathFinder.TargetPlace == null && (!reachable || knownDistance > ambushRadius && !inCover)
            && !(inCover && knownDistance <= ambushRadius);
        bool refused = b.Decision.EnemyDecisions.AllSearchRoutesRefused(Enemy, stamp);
        float wait = reachable ? 90f : 45f;
        duration = staleCover.Observe(Enemy, now, stamp, position, point, .5f,
            cover && b.Decision.EnemyDecisions.IsNativeFallbackFor(Enemy, now) && (!reachable || refused));
        if (duration >= wait && silence >= wait)
        {
            ClearSearchWatch();
            return reachable ? "refused-stale-seek-cover" : "unreachable-stale-seek-cover";
        }
        return null;
    }
}
