using EFT;
using SAIN.Layers.Combat.Solo;
using SAIN.Layers.Combat.Solo.Cover;
using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.WeaponFunction;

public partial class AimDownSightsController
{
    private readonly TravelAim travel = new();
    private float nextTravel;
    private float lastFire = -1000;
    private bool nativeTravelWish;

    public bool SightsLoweredWhileMoving
    {
        get { return travel.Active && BotOwner.WeaponManager.ShootController?.IsAiming == false; }
    }

    internal void GivePriorityToFire()
    {
        float now = Time.time;
        lastFire = now;
        if (!travel.Active)
        {
            return;
        }
        travel.Release(now);
        RestoreTravelAim();
    }

    private void RestoreTravelAim()
    {
        if (
            !Bot.SAINLayersActive
            || !Bot.BotActive
            || Bot.IsDead
            || Bot.GameEnding
            || BotOwner.WeaponManager?.ShootController?.IsAiming != false
            || !TacticalIntegration.Allows(Bot)
        )
        {
            return;
        }
        var enemy = Bot.GoalEnemy;
        nativeTravelWish = ShallAimDownSights(enemy?.KnownPlaces.LastKnownPosition, enemy);
        SetADS(nativeTravelWish, true);
    }

    private bool UpdateTravelAim()
    {
        float now = Time.time;
        var config = SAINPlugin.LoadedPreset.GlobalSettings.General.TravelAim;
        bool owned = travel.Active;
        if (!owned && (now < nextTravel || !config.Enabled))
        {
            return false;
        }
        nextTravel = now + config.Refresh;
        var decision = Bot.Decision.CurrentCombatDecision;
        var route = Bot.CurrentAction switch
        {
            SeekCoverAction when decision == ECombatDecision.SeekCover => TravelAimRoute.Cover,
            SeekCoverAction when decision == ECombatDecision.Retreat => TravelAimRoute.Retreat,
            AvoidGrenadeAction => TravelAimRoute.Flee,
            RushEnemyAction when decision == ECombatDecision.RushEnemy => TravelAimRoute.Push,
            _ => TravelAimRoute.None,
        };
        if (!owned && route == TravelAimRoute.None)
        {
            return false;
        }
        var path = Bot.Mover.ActivePath;
        bool safe =
            Bot.SAINLayersActive
            && Bot.BotActive
            && !Bot.IsDead
            && !Bot.GameEnding
            && path?.Moving == true
            && !path.Crawling
            && path.Status != EBotMoveStatus.DoorInteraction
            && !Bot.DoorTactic.Active
            && !Bot.Player.IsInPronePose
            && !Bot.Player.IsSprintEnabled
            && !Bot.Mover.Running
            && Bot.Cover.CoverInUse == null
            && Bot.Player.HandsController is Player.FirearmController
            && BotOwner.WeaponManager?.HaveBullets == true
            && !BotOwner.ShootData.Shooting
            && !Bot.ManualShoot.Shooting
            && Bot.ManualShoot.Reason == EShootReason.None
            && Bot.Aim.AimStatus == AimStatus.NoTarget
            && TacticalRoleScope.Supports(Bot)
            && TacticalIntegration.Allows(Bot);
        var speed = Bot.Player.Velocity;
        speed.y = 0;
        bool lower = travel.Lower(
            config,
            now,
            owned ? nativeTravelWish : AimingDownSights,
            route,
            Bot.GoalEnemy?.EnemyProfileId,
            safe,
            speed.magnitude,
            now - lastFire
        );
        var journal = Bot.DiagnosticJournal;
        if (journal?.Sample(Bot.ProfileId, "M10") == true)
        {
            journal.Detail(
                Bot,
                "M10",
                "evaluated",
                new
                {
                    route = route.ToString(),
                    safe,
                    owned,
                    speed = speed.magnitude,
                    secondsSinceFire = now - lastFire,
                    lower,
                },
                Bot.GoalEnemy?.EnemyProfileId
            );
        }
        if (!lower)
        {
            if (owned)
            {
                RestoreTravelAim();
            }
            return false;
        }
        // Preserve the most recent native wish. Another action may update it while sights are down.
        nativeTravelWish = true;
        if (!owned || AimingDownSights || BotOwner.WeaponManager.ShootController?.IsAiming == true)
        {
            SetADS(false, true);
        }
        return true;
    }
}
