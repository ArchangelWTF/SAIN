using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SPT.Reflection.Patching;
using UnityEngine;

namespace SAIN.Patches.Fixes;

internal sealed class FirstAidStartPatch : ModulePatch
{
    private static readonly ConditionalWeakTable<BotFirstAid, StartTime> _starts = new();

    internal static float TimeSinceStart(BotFirstAid aid)
    {
        return _starts.TryGetValue(aid, out var start) ? Time.time - start.Value : float.PositiveInfinity;
    }

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotFirstAid), nameof(BotFirstAid.ApplyToSelf));
    }

    [PatchPrefix]
    private static void RecordStart(BotFirstAid __instance)
    {
        _starts.GetOrCreateValue(__instance).Value = Time.time;
    }

    private sealed class StartTime
    {
        public float Value;
    }
}
