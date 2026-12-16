using EFT;
using EFT.InventoryLogic;

namespace SAIN.SAINComponent.Classes.Mover;

public partial class DoorOpener
{
    // COMET D15 waits for EFT's own kick and weapon recovery. EFT can start this
    // interaction itself, before the bot returns to SAIN's manual path follower.
    private enum BreachWait
    {
        Idle,
        Waiting,
        Released,
    }

    private BreachWait _breachWait;
    private float _breachStarted;
    private const float BreachWatchdog = 8f;

    internal void ResetTacticalTransit()
    {
        _breachWait = BreachWait.Idle;
        _breachStarted = 0;
        ResetDoorMaintenance();
        ForgetTransit();
    }

    internal bool HoldForNativeBreach(float now)
    {
        var state = Player?.MovementContext?.CurrentState?.Name;
        bool breaching = state == EPlayerState.BreachDoor;
        if (!breaching && _breachWait != BreachWait.Waiting)
        {
            _breachWait = BreachWait.Idle;
            return false;
        }

        if (_breachWait == BreachWait.Released)
        {
            return false;
        }

        if (
            !state.HasValue
            || !SAINPlugin.LoadedPreset.GlobalSettings.General.Doors.NativeDoorEntry
            || !Bot.SAINLayersActive
            || !TacticalRoleScope.Supports(Bot)
            || !TacticalIntegration.Allows(Bot)
            || !HasBreachContact()
        )
        {
            _breachWait = breaching ? BreachWait.Released : BreachWait.Idle;
            return false;
        }

        if (_breachWait == BreachWait.Idle)
        {
            _breachStarted = now;
            _breachWait = BreachWait.Waiting;
        }

        if (now < _breachStarted || now - _breachStarted >= BreachWatchdog)
        {
            _breachWait = breaching ? BreachWait.Released : BreachWait.Idle;
            return false;
        }

        if (
            breaching
            || state is EPlayerState.Approach or EPlayerState.DoorInteraction or EPlayerState.Open
            || BotOwner.DoorOpener.Interacting
            || Player.HandsController?.Item is not Weapon
            || Player.HandsController is IGrenadeController
            || BotOwner.WeaponManager?.HaveBullets != true
        )
        {
            return true;
        }

        _breachWait = BreachWait.Idle;
        return false;
    }

    private bool HasBreachContact()
    {
        var enemy = Bot.GoalEnemy;
        if (
            enemy == null
            || string.IsNullOrEmpty(enemy.EnemyProfileId)
            || enemy.EnemyProfileId == Bot.ProfileId
            || Bot.Squad?.Members?.ContainsKey(enemy.EnemyProfileId) == true
        )
        {
            return false;
        }

        var group = BotOwner.BotsGroup;
        var other = enemy.EnemyPlayer?.AIData?.BotOwner;
        return group == null || other == null || (!ReferenceEquals(group, other.BotsGroup) && !group.Contains(other));
    }
}
