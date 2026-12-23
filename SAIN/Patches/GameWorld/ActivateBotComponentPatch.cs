using System.Reflection;
using EFT;
using HarmonyLib;
using SAIN.Components;

namespace SAIN.Patches.GameWorld;

/// <summary>
/// This patch makes sure that whenever a new bot is activated, that bot is also activated in SAIN
/// </summary>
public class ActivateBotComponentPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
#if SPT5_IL2CPP
        return AccessTools.Method(typeof(BotOwner), nameof(BotOwner.Activate));
#else
        return AccessTools.Method(typeof(BotOwner), nameof(BotOwner.method_10));
#endif
    }

    [PatchPostfix]
    public static void PatchPostfix(ref BotOwner __instance)
    {
        var component = __instance.GetComponent<BotComponent>();

        if (component != null)
        {
            component.Activate(__instance);
        }
    }
}
