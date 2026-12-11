using System.Reflection;
using HarmonyLib;
using SAIN.SAINComponent.Classes.Decision;
using SPT.Reflection.Patching;

namespace SAIN.Patches;

internal sealed class DefaultPrimaryReturnPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(BotWeaponSelector), nameof(BotWeaponSelector.ChangeToMain));

    [PatchPrefix]
    private static bool CanReturn(BotWeaponSelector __instance) => RifleReloadCheck.AllowsDefaultPrimary(__instance);
}
