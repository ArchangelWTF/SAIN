using EFT;
using SAIN.Layers.Combat.Solo;
using SAIN.Layers.Combat.Solo.Cover;
using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.WeaponFunction;

public partial class AimDownSightsController
{
    private readonly TravelAim _travel = new();
    private float _nextTravel;
    private float _lastFire = -1000;
    private bool _nativeTravelWish;

    public bool SightsLoweredWhileMoving
    {
        get { return _travel.Active && BotOwner.WeaponManager.ShootController?.IsAiming == false; }
    }

    internal void GivePriorityToFire()
    {
        float now = Time.time;
        _lastFire = now;
        if (!_travel.Active)
        {
            return;
        }
        _travel.Release(now);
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
        _nativeTravelWish = ShallAimDownSights(enemy?.KnownPlaces.LastKnownPosition, enemy);
        SetADS(_nativeTravelWish, true);
    }

    private bool UpdateTravelAim()
    {
        float now = Time.time;
        var config = SAINPlugin.LoadedPreset.GlobalSettings.General.TravelAim;
        bool owned = _travel.Active;
        if (!owned && (now < _nextTravel || !config.Enabled))
        {
            return false;
        }
        _nextTravel = now + config.Refresh;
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
        bool lower = _travel.Lower(
            config,
            now,
            owned ? _nativeTravelWish : AimingDownSights,
            route,
            Bot.GoalEnemy?.EnemyProfileId,
            safe,
            speed.magnitude,
            now - _lastFire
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
                    secondsSinceFire = now - _lastFire,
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
        _nativeTravelWish = true;
        if (!owned || AimingDownSights || BotOwner.WeaponManager.ShootController?.IsAiming == true)
        {
            SetADS(false, true);
        }
        return true;
    }
}
