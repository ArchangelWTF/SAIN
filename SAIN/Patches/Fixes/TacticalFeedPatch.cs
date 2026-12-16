using System.Reflection;
using EFT.InventoryLogic;
using HarmonyLib;
using SAIN.SAINComponent.Classes;
using SAIN.SAINComponent.Classes.Decision;
using SPT.Reflection.Patching;

namespace SAIN.Patches;

internal sealed class TacticalFeedPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.PropertyGetter(typeof(BotWeaponManager), nameof(BotWeaponManager.HaveBullets));
    }

    [PatchPostfix]
    private static void CheckFeed(BotWeaponManager __instance, ref bool __result)
    {
        if (
            !__result
            || __instance.CurrentWeapon is not Weapon weapon
            || weapon.ChamberAmmoCount > __instance.CriticalBulletCount
            || SAINPlugin.LoadedPreset?.GlobalSettings.General.TacticalLoadout.CheckMagazineGain != true
            || __instance.Selector?._owner is not { } owner
            || !SAINEnableClass.GetSAIN(owner.ProfileId, out var bot)
            || !TacticalRoleScope.OwnsNativeCorrections(bot)
        )
        {
            return;
        }

        if (ReloadMagazineGain.NonfeedingMagazine(weapon))
        {
            __result = false;
        }
    }
}
