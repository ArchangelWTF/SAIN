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
    [ThreadStatic] private static BotComponent checking;
    private readonly BotComponent previous;

    internal RifleReloadCheck(BotComponent bot)
    {
        previous = checking;
        checking = SAINPlugin.LoadedPreset?.GlobalSettings.General.TacticalLoadout.TacticalWeaponSwitch == true &&
            TacticalRoleScope.OwnsNativeCorrections(bot) ? bot : null;
    }

    public void Dispose() => checking = previous;

    internal static bool CareHasPriority(BotComponent bot) =>
        bot.BotOwner.Medecine.Using || bot.BotOwner.GetPlayer.HandsController is IMedsController ||
        bot.Decision.CurrentSelfDecision is ESelfActionType.FirstAid or ESelfActionType.Surgery or ESelfActionType.Stims;

    private static BotComponent ActiveBot(BotWeaponSelector selector) =>
        selector._owner != null && SAINPlugin.LoadedPreset?.GlobalSettings.General.TacticalLoadout.TacticalWeaponSwitch == true &&
        SAINEnableClass.GetSAIN(selector._owner.ProfileId, out var bot) && bot.SAINLayersActive &&
        TacticalRoleScope.OwnsNativeCorrections(bot) ? bot : null;

    internal static bool AllowsDraw(BotWeaponSelector selector, EquipmentSlot slot, bool changeToMain = false)
    {
        // EFT requests support with false. W02 explicitly draws the holster with true,
        // including when it wins a ranked reload decision with a few rounds left.
        if (slot == EquipmentSlot.Holster && changeToMain) return true;
        bool inQuery = checking != null && ReferenceEquals(checking.BotOwner.WeaponManager.Selector, selector);
        var bot = inQuery ? checking : slot == EquipmentSlot.Holster ? ActiveBot(selector) : null;
        if (bot == null || slot is not (EquipmentSlot.FirstPrimaryWeapon or EquipmentSlot.SecondPrimaryWeapon
            or EquipmentSlot.Holster or EquipmentSlot.Scabbard))
            return true;

        var player = selector._owner.GetPlayer;
        var equipment = player.Inventory?.Equipment;
        if (equipment == null) return true;
        var first = equipment.GetSlot(EquipmentSlot.FirstPrimaryWeapon)?.ContainedItem as Weapon;
        var second = equipment.GetSlot(EquipmentSlot.SecondPrimaryWeapon)?.ContainedItem as Weapon;
        var pistol = equipment.GetSlot(EquipmentSlot.Holster)?.ContainedItem as Weapon;
        int equipped = (first != null ? 1 : 0) + (second != null ? 1 : 0) + (pistol != null ? 1 : 0);
        if (equipped < 2) return true;
        var target = slot switch
        {
            EquipmentSlot.FirstPrimaryWeapon => first,
            EquipmentSlot.SecondPrimaryWeapon => second,
            EquipmentSlot.Holster => pistol,
            _ => null
        };
        if (target == null && slot != EquipmentSlot.Scabbard) return true;
        if (CareHasPriority(bot)) return false;
        if (player.HandsController is not Player.FirearmController gun || gun.Item is not Weapon held ||
            held != first && held != second && held != pistol) return true;
        if (gun.IsInInteraction() || gun.IsInReloadOperation())
            return false;
        if (CanFire(held))
        {
            if (target != null && held != target)
                bot.Info.WeaponInfo.ReportRetainedRifle(held, target, inQuery ? "reload check" : "native support");
            return false;
        }
        if (slot == EquipmentSlot.Scabbard) return !CanFire(first) && !CanFire(second) && !CanFire(pistol);
        return held != target && CanFire(target);
    }

    // The native selector also tries to go back to main every update after it loses sight.
    // A loaded backup can finish the encounter until the main gun is usable again.
    internal static bool AllowsDefaultPrimary(BotWeaponSelector selector)
    {
        var owner = selector._owner;
        if (selector._mainWeapon is not (EquipmentSlot.FirstPrimaryWeapon or EquipmentSlot.SecondPrimaryWeapon) ||
            selector.EquipmentSlot is not (EquipmentSlot.FirstPrimaryWeapon or EquipmentSlot.SecondPrimaryWeapon or EquipmentSlot.Holster) ||
            selector.EquipmentSlot == selector._mainWeapon ||
            !selector.IsWeaponReady || owner?.GetPlayer?.HandsController is not Player.FirearmController gun ||
            ActiveBot(selector) is not { } bot)
            return true;
        var equipment = owner.GetPlayer.Inventory?.Equipment;
        if (equipment?.GetSlot(selector.EquipmentSlot)?.ContainedItem is not Weapon secondary ||
            gun.Item != secondary || equipment.GetSlot(selector._mainWeapon)?.ContainedItem is not Weapon main) return true;
        if (CareHasPriority(bot) || gun.IsInInteraction() || gun.IsInReloadOperation()) return false;
        if (CanFire(main) || !CanFire(secondary)) return true;
        bot.Info.WeaponInfo.ReportRetainedRifle(secondary, main, "default return to unusable primary");
        return false;
    }

    private static bool CanFire(Weapon gun) => gun != null && gun.Repairable.Durability > 0 &&
        gun.MalfState.State == Weapon.EMalfunctionState.None && ReloadMagazineGain.Loaded(gun) > 0;
}
