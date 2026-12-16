using System.Reflection;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using HarmonyLib;
using SAIN.SAINComponent.Classes.Tactics;
using SPT.Reflection.Patching;

namespace SAIN.Patches.GameWorld;

public sealed class TacticalMedicalConsumptionPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(MedEffectHelper), nameof(MedEffectHelper.RemoveItem), new[] { typeof(Item) });
    }

    [PatchPostfix]
    private static void After(Item item, bool __result)
    {
        if (__result)
        {
            DoorTacticClass.ObserveConsumedMedical(item);
        }
    }
}
