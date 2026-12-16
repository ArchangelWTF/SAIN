using System.Reflection;
using EFT.Interactive;
using HarmonyLib;
using SPT.Reflection.Patching;

namespace SAIN.SAINComponent.Classes.Mover;

internal sealed class NewDoorInteractionPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(WorldInteractiveObject), "LockForInteraction");
    }

    [PatchPrefix]
    public static void Prefix(WorldInteractiveObject __instance)
    {
        DoorOpener.AdvanceDoorGeneration(__instance);
    }
}

internal sealed class SmoothDoorMotionPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(WorldInteractiveObject), "InitializeSmoothOpenInteraction");
    }

    [PatchPrefix]
    public static void Prefix(WorldInteractiveObject __instance)
    {
        DoorOpener.AdvanceDoorGeneration(__instance);
    }
}
