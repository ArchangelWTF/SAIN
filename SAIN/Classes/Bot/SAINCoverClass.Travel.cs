using EFT;
using SAIN.Models.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.Classes.Mover;
using UnityEngine;
using UnityEngine.AI;

namespace SAIN.SAINComponent.Classes;

public partial class SAINCoverClass
{
    private const string FacingReason = "Facing a recent contact on the way to cover";
    private IBotPathData _facingPath;
    private Vector3 _facingPosition;
    private Enemy _facingEnemy;
    private bool _watchingWhileLimping;

    private bool WantsContactFacing
    {
        get
        {
            return _facingPath != null
                && _facingPath == Bot.Mover.ActivePath
                && (_watchingWhileLimping ? !Player.MovementContext.CanSprint : _facingPath.SprintReason == FacingReason)
                && !Player.IsSprintEnabled;
        }
    }

    private FacingWindow _travelFacing;

    public bool FacingContactWhileWalking
    {
        get { return _travelFacing.Ready(Time.time) && PhysicallyFacingContact; }
    }

    private bool PhysicallyFacingContact
    {
        get
        {
            if (!WantsContactFacing || !_facingPath.Moving || !ReferenceEquals(_facingEnemy, Bot.GoalEnemy))
            {
                return false;
            }

            var velocity = Player.Velocity;
            var look = Bot.LookDirection;
            var contact = _facingPosition - Bot.Position;
            return CoverTravelObservation.Facing(velocity.x * velocity.x + velocity.z * velocity.z, look.x, look.z, contact.x, contact.z);
        }
    }

    private bool TravelInScope()
    {
        return SAINPlugin.LoadedPreset.GlobalSettings.General.CoverTravel.Enabled
            && Bot.SAINLayersActive
            && Bot.BotActive
            && !Bot.IsDead
            && !Bot.GameEnding
            && TacticalRoleScope.Supports(Bot)
            && TacticalIntegration.Allows(Bot);
    }

    private void UpdateTravelFacing(Enemy enemy)
    {
        var path = Bot.Mover.ActivePath;
        var cover = CoverPoint_MovingTo;
        var config = SAINPlugin.LoadedPreset.GlobalSettings.General.CoverTravel;
        if (
            enemy == null
            || !ReferenceEquals(enemy, Bot.GoalEnemy)
            || !enemy.Seen
            || enemy.KnownPlaces.LastSeenPlace is not { } sight
            || cover == null
            || cover.Collider == null
            || cover.Spotted
            || CoverInUse != null
            || path?.Moving != true
            || path.Crawling
            || path.PathStatus != NavMeshPathStatus.PathComplete
            || !TravelInScope()
        )
        {
            ReleaseTravelFacing(enemy);
            return;
        }

        var toCover = cover.Position - Bot.Position;
        toCover.y = 0;
        // The distance and short-dash settings decide when to give up a sprint.
        // A limping bot has no sprint to trade. Keep the path's request intact
        // so the bot can run again as soon as its leg permits it.
        bool watch = CanWatchWhileLimping(enemy, config.VisionAge);
        // A rescan can reject the destination while its route is still active.
        // Keep watching the threat until the mover replaces that route.
        if (
            !watch
            && (cover.CoverData.IsBad || !config.FaceContact(enemy.TimeSinceSeen, (sight.Position - Bot.Position).sqrMagnitude, toCover.sqrMagnitude))
        )
        {
            ReleaseTravelFacing(enemy);
            return;
        }

        if (!watch && path.SprintReason != FacingReason)
        {
            path.RequestEndSprint(ESprintUrgency.High, FacingReason);
        }

        if (!ReferenceEquals(_facingPath, path) || !ReferenceEquals(_facingEnemy, enemy))
        {
            _travelFacing = default;
        }

        _facingPath = path;
        _watchingWhileLimping = watch;
        _facingEnemy = enemy;
        _facingPosition = sight.Position;
        _travelFacing.Observe(Time.time, PhysicallyFacingContact);
    }

    private bool CanWatchWhileLimping(Enemy enemy, float memory)
    {
        var movement = Player.MovementContext;
        if (
            movement.CanSprint
            || !(movement.PhysicalConditionIs(EPhysicalCondition.LeftLegDamaged) || movement.PhysicalConditionIs(EPhysicalCondition.RightLegDamaged))
            || BotOwner.Medecine.Using
            || Bot.DoorOpener.ProtectEntryPath
            || Bot.Flashed.IsFlashed
            || Player.HandsController is not Player.FirearmController
        )
        {
            return false;
        }

        // Losing visual contact during a reload must not turn a recent personal
        // sighting into a live target. Only steer toward the stored sight point.
        float age = enemy.TimeSinceSeen;
        return age >= 0
            && age < memory
            && enemy.InLineOfSight
            && enemy.CanShoot
            && (BotOwner.WeaponManager.Reload.Reloading || BotOwner.WeaponManager.HaveBullets);
    }

    private void ReleaseTravelFacing(Enemy enemy)
    {
        var prior = _facingPath;
        _travelFacing = default;
        _facingPath = null;
        _watchingWhileLimping = false;
        _facingEnemy = null;
        if (
            prior == null
            || !ReferenceEquals(prior, Bot.Mover.ActivePath)
            || prior.SprintReason != FacingReason
            || !Bot.BotActive
            || Bot.IsDead
            || Bot.GameEnding
            || !TacticalIntegration.Allows(Bot)
        )
        {
            return;
        }

        if (CheckStartRun(enemy, out var reason))
        {
            prior.RequestStartSprint(ESprintUrgency.High, reason);
        }
        else
        {
            prior.RequestEndSprint(ESprintUrgency.High, reason);
        }
    }

    internal bool SteerCoverWalker(Enemy enemy, bool busy)
    {
        if (Player.IsSprintEnabled || !Bot.Mover.Moving || Player.Velocity.sqrMagnitude < .25f || !TravelInScope())
        {
            return false;
        }

        var cover = CoverInUse ?? CoverPoint_MovingTo;
        if (cover != null && (cover.BotInThisCover || (cover.Position - Bot.Position).sqrMagnitude < 9))
        {
            return false;
        }

        if (
            ReferenceEquals(enemy, _facingEnemy)
            && WantsContactFacing
            && !Bot.ManualShoot.Shooting
            && Bot.ManualShoot.Reason == EShootReason.None
            && (Bot.Aim.AimStatus == AimStatus.NoTarget || (_watchingWhileLimping && busy && BotOwner.WeaponManager.Reload.Reloading))
        )
        {
            if (busy)
            {
                Bot.Aim.LoseAimTarget();
            }

            Bot.Steering.LookToPoint(_facingPosition + Vector3.up * 1.3f);
            return true;
        }

        if (busy)
        {
            if (cover == null)
            {
                return false;
            }

            Bot.Aim.LoseAimTarget();
            Bot.Steering.LookToMovingDirection();
            return true;
        }

        float fire = BotOwner.Memory.UnderFireTime;
        if (
            fire > 0 && Time.time - fire < 3
            || enemy?.IsVisible == true
            || enemy?.Seen == true
                && enemy.TimeSinceSeen < 4
                && enemy.LastKnownPosition is Vector3 known
                && (known - Bot.Position).sqrMagnitude < 900
        )
        {
            return false;
        }

        Bot.Steering.LookToMovingDirection();
        return true;
    }
}
