using System.Reflection;
using HarmonyLib;
using SAIN.Components;
using SPT.Reflection.Patching;

namespace SAIN.Patches.GameWorld;

public sealed class DisposeGameWorldPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(EFT.GameWorld), nameof(EFT.GameWorld.Dispose));
    }

    [PatchPrefix]
    public static void Prefix(EFT.GameWorld __instance)
    {
        // EFT's static OnDispose event has no sender and EFT clears its subscribers after each raid.
        if (__instance.TryGetComponent<GameWorldComponent>(out var component) && ReferenceEquals(component.GameWorld, __instance))
        {
            component.DestroyComponent();
        }
    }
}
