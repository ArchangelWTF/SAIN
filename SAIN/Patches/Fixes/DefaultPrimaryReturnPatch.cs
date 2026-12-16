using System.Reflection;
using HarmonyLib;
using SAIN.SAINComponent.Classes.Decision;
using SPT.Reflection.Patching;

namespace SAIN.Patches;

internal sealed class MedicalIdleSelectionPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotWeaponSelector), nameof(BotWeaponSelector.ManualUpdate));
    }

    [PatchPrefix]
    private static bool AllowIdle(BotWeaponSelector __instance)
    {
        return RifleReloadCheck.AllowIdleUpdate(__instance);
    }
}

internal sealed class MedicalReturnPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotWeaponSelector), nameof(BotWeaponSelector.TakePrevWeapon));
    }

    [PatchPrefix]
    private static bool Restore(BotWeaponSelector __instance, ref bool __result)
    {
        if (!RifleReloadCheck.TryMedicalReturn(__instance))
        {
            return true;
        }

        __result = true;
        return false;
    }
}

internal sealed class DefaultPrimaryReturnPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotWeaponSelector), nameof(BotWeaponSelector.ChangeToMain));
    }

    [PatchPrefix]
    private static bool CanReturn(BotWeaponSelector __instance)
    {
        return RifleReloadCheck.AllowsDefaultPrimary(__instance);
    }
}
