using System;
using System.Reflection;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
using SPT.Reflection.Patching;

namespace SAIN.Patches;

internal sealed class WeaponDeviceInventoryPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(Player), nameof(Player.OnItemAddedOrRemoved));
    }

    [PatchPostfix]
    private static void InventoryChanged(Player __instance, Item item)
    {
        if (__instance?.IsAI == true && SAINEnableClass.GetSAIN(__instance.ProfileId, out var bot))
        {
            bot?.BotLight?.InventoryChanged();
            bot?.PlayerComponent?.Equipment?.OnInventoryChanged(item);
        }
    }
}

internal sealed class WeaponDeviceHolsterPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(Player.FirearmController), nameof(Player.FirearmController.Drop));
    }

    [PatchPrefix, HarmonyPriority(Priority.Last)]
    private static void BeforeDrop(Player.FirearmController __instance, bool __runOriginal)
    {
        if (!__runOriginal || __instance.Destroyed || __instance._player is not { IsAI: true } player)
        {
            return;
        }

        try
        {
            if (SAINEnableClass.GetSAIN(player.ProfileId, out var bot))
            {
                bot?.BotLight?.BeforeHolster(__instance);
            }
        }
        catch (Exception ex)
        {
            Logger.LogWarning($"Weapon device holster skipped: {ex.GetBaseException().Message}");
        }
    }
}
