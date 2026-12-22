using EFT;
using EFT.InventoryLogic;
using SAIN.Components;

namespace SAIN.SAINComponent.Classes.WeaponFunction;

internal static class SingleShotRecovery
{
    // A consumed trigger must not be forwarded to a newly started reload or weapon switch.
    internal static bool Check(BotComponent bot, Player.FirearmController gun, bool triggerRequested)
    {
        if (
            gun?.CurrentOperation is not Player.FirearmController.FireOperation op
            || op._singleFireCooldownTime > -1f
            || op.GetType() != typeof(Player.FirearmController.FireOperation)
            || op._readyToExit
            || gun.Destroyed
            || !ReferenceEquals(gun, bot.Player.HandsController)
            || !ReferenceEquals(op.Controller, gun)
            || !ReferenceEquals(gun, bot.BotOwner.WeaponManager?.ShootController)
            || !ReferenceEquals(op.Weapon, gun.Item)
            || gun.Item is RocketLauncher
            || gun.Item?.MalfState.State != Weapon.EMalfunctionState.None
            || gun.IsInLauncherMode()
            || !TacticalIntegration.HasNativeAuthority(bot)
        )
            return false;

        var action = SingleShotProgress.Decide(
            op._singleFireCooldownTime,
            op._readyToExit,
            op._isShotFired,
            triggerRequested && gun.SuitableForHandInput && gun.CheckVaulting() && gun.CanPressTrigger(),
            op._singleShotData.AmmoToFire != null,
            op._plannedAction != null || op._openInventory || gun.IsInventoryOpen()
        );
        if (action == SingleShotAction.Wait)
            return false;

        if (action == SingleShotAction.Release)
        {
            // FastForward would fire at the current muzzle direction, even if
            // the target disappeared. Let EFT run any queued switch instead.
            var pending = op._plannedAction;
            op.SetTriggerPressed(false);
            op._secondShotPlanned = false;
            op.ExitOperation();
            // A failed queued reload can call back without replacing the finished
            // operation. Leave it once rather than invoking the same callback again.
            if (
                pending != null
                && !gun.Destroyed
                && ReferenceEquals(bot.Player.HandsController, gun)
                && ReferenceEquals(gun.CurrentOperation, op)
                && op.State == Player.EOperationState.Finished
                && ReferenceEquals(op._plannedAction, pending)
            )
                op.SwitchToIdling();
        }
        else
        {
            op.FastForward();
        }

        return action != SingleShotAction.Finish;
    }
}
