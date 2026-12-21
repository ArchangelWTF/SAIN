using System;
using EFT;
using EFT.InventoryLogic;
using SAIN.Components;
using SAIN.Preset.Shared.Enums;

namespace SAIN.SAINComponent.Classes.Decision;

// EFT's CanReload can call TryChangeToMain or draw the support weapon before it returns.
// Only the current bot's reload query may constrain otherwise explicit primary draws.
internal readonly struct RifleReloadCheck : IDisposable
{
    [ThreadStatic]
    private static BotComponent _checking;

    private readonly BotComponent _previous;

    internal RifleReloadCheck(BotComponent bot)
    {
        _previous = _checking;
        _checking =
            SAINPlugin.LoadedPreset?.GlobalSettings.General.TacticalLoadout.TacticalWeaponSwitch == true
            && TacticalRoleScope.OwnsNativeCorrections(bot)
                ? bot
                : null;
    }

    public void Dispose()
    {
        _checking = _previous;
    }

    internal static bool CareHasPriority(BotComponent bot)
    {
        return bot.BotOwner.Medecine.Using
            || bot.BotOwner.GetPlayer.HandsController is IMedsController
            || bot.Decision.CurrentSelfDecision is ESelfActionType.FirstAid or ESelfActionType.Surgery or ESelfActionType.Stims;
    }

    private static BotComponent ActiveBot(BotWeaponSelector selector, bool requireLayer = true)
    {
        return
            selector._owner != null
            && SAINPlugin.LoadedPreset?.GlobalSettings.General.TacticalLoadout.TacticalWeaponSwitch == true
            && SAINEnableClass.GetSAIN(selector._owner.ProfileId, out var bot)
            && (!requireLayer || bot.SAINLayersActive)
            && TacticalRoleScope.OwnsNativeCorrections(bot)
            ? bot
            : null;
    }

    internal static bool AllowsDraw(BotWeaponSelector selector, EquipmentSlot slot, bool changeToMain = false)
    {
        // EFT requests support with false. W02 explicitly draws the holster with true,
        // including when it wins a ranked reload decision with a few rounds left.
        if (slot == EquipmentSlot.Holster && changeToMain)
        {
            return true;
        }

        bool inQuery = _checking != null && ReferenceEquals(_checking.BotOwner.WeaponManager.Selector, selector);
        var bot =
            inQuery ? _checking
            : slot == EquipmentSlot.Holster ? ActiveBot(selector)
            : null;
        if (
            bot == null
            || slot
                is not (
                    EquipmentSlot.FirstPrimaryWeapon
                    or EquipmentSlot.SecondPrimaryWeapon
                    or EquipmentSlot.Holster
                    or EquipmentSlot.Scabbard
                )
        )
        {
            return true;
        }

        var player = selector._owner.GetPlayer;
        var equipment = player.Inventory?.Equipment;
        if (equipment == null)
        {
            return true;
        }

        var first = equipment.GetSlot(EquipmentSlot.FirstPrimaryWeapon)?.ContainedItem as Weapon;
        var second = equipment.GetSlot(EquipmentSlot.SecondPrimaryWeapon)?.ContainedItem as Weapon;
        var pistol = equipment.GetSlot(EquipmentSlot.Holster)?.ContainedItem as Weapon;
        int equipped = (first != null ? 1 : 0) + (second != null ? 1 : 0) + (pistol != null ? 1 : 0);
        if (equipped < 2)
        {
            return true;
        }

        var target = slot switch
        {
            EquipmentSlot.FirstPrimaryWeapon => first,
            EquipmentSlot.SecondPrimaryWeapon => second,
            EquipmentSlot.Holster => pistol,
            _ => null,
        };
        if (target == null && slot != EquipmentSlot.Scabbard)
        {
            return true;
        }

        if (CareHasPriority(bot))
        {
            return false;
        }

        if (
            player.HandsController is not Player.FirearmController gun
            || gun.Item is not Weapon held
            || held != first && held != second && held != pistol
        )
        {
            return true;
        }

        if (gun.IsInInteraction() || gun.IsInReloadOperation() || bot.Info.WeaponInfo.Reserve.CanWait(held, UnityEngine.Time.time))
        {
            return false;
        }

        if (CanFire(held))
        {
            if (target != null && held != target)
            {
                bot.Info.WeaponInfo.ReportRetainedRifle(held, target, inQuery ? "reload check" : "native support");
            }

            return false;
        }

        if (slot == EquipmentSlot.Scabbard)
        {
            return !CanFire(first) && !CanFire(second) && !CanFire(pistol);
        }

        return held != target && CanFire(target);
    }

    // Idle selection runs even when a different layer owns the hands. The native
    // completion and cancellation callbacks still need to restore an item.
    internal static bool AllowIdleUpdate(BotWeaponSelector selector)
    {
        // A door feint can temporarily have no item in hands. Only suspend the
        // periodic selector, so explicit restoration and cancellation still run.
        if (
            selector._owner is { } owner
            && SAINEnableClass.GetSAIN(owner.ProfileId, out var actor)
            && actor?.DoorTactic?.OwnsIdleSelection == true
        )
        {
            return false;
        }

        if (selector._owner?.Medecine?.Using == true)
        {
            return ActiveBot(selector, requireLayer: false) == null;
        }

        // A medical callback can restore the second slot before W03 makes a selection.
        // Do not let the next idle tick undo the handoff. Explicit requests still win.
        return selector.EquipmentSlot != EquipmentSlot.SecondPrimaryWeapon || AllowsDefaultPrimary(selector, idle: true);
    }

    internal static bool TryMedicalReturn(BotWeaponSelector selector)
    {
        var owner = selector._owner;
        if (
            owner == null
            || (owner.Medecine?.Using != true && owner.GetPlayer?.HandsController is not IMedsController)
            || !selector.IsWeaponReady
            || ActiveBot(selector, requireLayer: false) == null
        )
        {
            return false;
        }

        var equipment = owner.GetPlayer?.Inventory?.Equipment;
        var previous =
            selector.EquipmentSlot == EquipmentSlot.SecondPrimaryWeapon ? EquipmentSlot.SecondPrimaryWeapon : selector._mainWeapon;
        if (
            previous is not (EquipmentSlot.FirstPrimaryWeapon or EquipmentSlot.SecondPrimaryWeapon)
            || equipment?.GetSlot(previous)?.ContainedItem is not Weapon last
            || CanFire(last)
        )
        {
            return false;
        }

        var other = previous == EquipmentSlot.FirstPrimaryWeapon ? EquipmentSlot.SecondPrimaryWeapon : EquipmentSlot.FirstPrimaryWeapon;
        if (equipment.GetSlot(other)?.ContainedItem is not Weapon usable || !CanFire(usable))
        {
            return false;
        }

        // Submit through the selector so EFT still owns the callback and slot state.
        // On refusal let the original method run, including its native fallback.
        return selector.TryChangeToSlot(other, true);
    }

    // The native selector also tries to go back to main every update after it loses sight.
    // A loaded backup can finish the encounter until the main gun is usable again.
    internal static bool AllowsDefaultPrimary(BotWeaponSelector selector, bool idle = false)
    {
        var owner = selector._owner;
        if (
            selector._mainWeapon is not (EquipmentSlot.FirstPrimaryWeapon or EquipmentSlot.SecondPrimaryWeapon)
            || selector.EquipmentSlot
                is not (EquipmentSlot.FirstPrimaryWeapon or EquipmentSlot.SecondPrimaryWeapon or EquipmentSlot.Holster)
            || selector.EquipmentSlot == selector._mainWeapon
            || !selector.IsWeaponReady
            || owner?.GetPlayer?.HandsController is not Player.FirearmController gun
            || ActiveBot(selector, requireLayer: false) is not { } bot
        )
        {
            return true;
        }

        var equipment = owner.GetPlayer.Inventory?.Equipment;
        if (
            equipment?.GetSlot(selector.EquipmentSlot)?.ContainedItem is not Weapon secondary
            || gun.Item != secondary
            || equipment.GetSlot(selector._mainWeapon)?.ContainedItem is not Weapon main
        )
        {
            return true;
        }

        // W03 also runs during a layer handoff. Do not let the next native idle
        // tick undo its switch to a usable primary. Leave explicit draws alone.
        if (!idle && !bot.SAINLayersActive && !bot.Info.WeaponInfo.OwnsDraw(secondary, "W03"))
        {
            return true;
        }

        if (bot.SAINLayersActive && (CareHasPriority(bot) || gun.IsInInteraction() || gun.IsInReloadOperation()))
        {
            return false;
        }

        if (bot.Info.WeaponInfo.Reserve.Retain(secondary, main, UnityEngine.Time.time))
        {
            return false;
        }

        // EFT's idle tick can recall the bolt-action before W05 even sees its rifle ready.
        // Keep only that exact indoor draw. Explicit changes and medical callbacks still run.
        if (
            idle
            && main.BoltAction
            && !secondary.BoltAction
            && secondary.WeapClass == "assaultRifle"
            && bot.Info.WeaponInfo.OwnsDraw(secondary, "W05")
            && Indoors(owner.GetPlayer)
            && CanFire(secondary)
        )
        {
            return false;
        }

        if (CanFire(main) || !CanFire(secondary))
        {
            return true;
        }

        if (!idle)
        {
            bot.Info.WeaponInfo.ReportRetainedRifle(secondary, main, "default return to unusable primary");
        }

        return false;
    }

    internal static bool Indoors(Player player)
    {
        return player.AIData.EnvironmentId != 0 || player.Environment == EnvironmentType.Indoor;
    }

    private static bool CanFire(Weapon gun)
    {
        return gun != null
            && gun.Repairable.Durability > 0
            && gun.MalfState.State == Weapon.EMalfunctionState.None
            && ReloadMagazineGain.Loaded(gun) > 0;
    }
}
