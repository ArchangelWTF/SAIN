using System.Reflection;
using HarmonyLib;
using SPT.Reflection.Patching;

namespace SAIN.Patches.Fixes;

/// <summary>
///     Ignores stop calls from a stale first aid timer. Every use starts a 30 second timer that is never cancelled, so an old one would end the current use
/// </summary>
internal sealed class StaleFirstAidTimerPatch : ModulePatch
{
    private const float GAME_TIMER = 30f;
    private const float TIMER_SLACK = 0.5f;

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotFirstAid), nameof(BotFirstAid.StopUse));
    }

    [PatchPrefix]
    private static bool SkipStaleTimer(BotFirstAid __instance)
    {
        return __instance._using && FirstAidStartPatch.TimeSinceStart(__instance) >= GAME_TIMER - TIMER_SLACK;
    }
}
