using System.Reflection;
using EFT;
using EFT.Interactive;
using HarmonyLib;
using SAIN.Components;
using SPT.Reflection.Patching;

namespace SAIN.Patches.GameWorld;

public sealed class TacticalDoorBreachPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BreachDoorState), nameof(BreachDoorState.ExecuteDoorInteraction));
    }

    [PatchPrefix]
    private static void Before(WorldInteractiveObject interactive, out bool __state)
    {
        __state = interactive is Door door && !door.IsBroken;
    }

    [PatchPostfix]
    private static void After(WorldInteractiveObject interactive, InteractionResult interactionResult, Player user, bool __state)
    {
        if (__state && interactionResult.InteractionType == EInteractionType.Breach && interactive is Door { IsBroken: true } door)
        {
            user?.AIData?.BotOwner?.GetComponent<BotComponent>()?.DoorOpener?.ObserveTacticalBreach(door);
        }
    }
}
