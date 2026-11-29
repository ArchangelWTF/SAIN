using System.Reflection;
using EFT;
using Comfort.Common;
using HarmonyLib;
using SAIN.Components;

namespace SAIN.Patches.GameWorld;

/// <summary>
/// This patch makes sure that when the <see cref="BotsController">BotsController</see> is activated, it also activates in SAIN's <see cref="GameWorldComponent">GameWorldComponent</see>
/// </summary>
public class GetBotControllerPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotsController), nameof(BotsController.Init));
    }

    [PatchPostfix]
    public static void Patch(BotsController __instance)
    {
        GameWorldComponent gameWorld = AddGameWorldPatch.EnsureInitialized(Singleton<EFT.GameWorld>.Instance);
        if (gameWorld == null)
        {
            Logger.LogError("SAIN could not initialize the raid world before BotsController.Init completed");
            return;
        }
        gameWorld.Activate(__instance);
    }
}
