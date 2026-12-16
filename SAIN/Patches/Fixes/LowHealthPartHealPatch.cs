using System.Reflection;
using HarmonyLib;
using SPT.Reflection.Patching;

namespace SAIN.Patches.Fixes;

/// <summary>
///     Lets bots heal any part that is not destroyed. The game skips parts at or under 5 percent, which leaves a limb restored by surgery at 1 health
/// </summary>
internal sealed class LowHealthPartHealPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.PropertyGetter(typeof(BotFirstAid), nameof(BotFirstAid.min_percent));
    }

    [PatchPostfix]
    private static void AllowAnyLivePart(ref float __result)
    {
        __result = 0f;
    }
}
