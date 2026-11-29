using System.Reflection;
using EFT;
using EFT.Ballistics;
using EFT.InventoryLogic;
using HarmonyLib;
using SAIN.Components;

namespace SAIN.Patches.BotHearing;

/// <summary>
/// This patch enables registering shots in the game world, allowing bots to track if bullets flew by them
/// </summary>
public class RegisterShotPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
#if SPT5_IL2CPP
        return AccessTools.Method(typeof(BallisticsCalculator), nameof(BallisticsCalculator.Shoot), [typeof(Shot)]);
#else
        return AccessTools.Method(typeof(Player.FirearmController), nameof(Player.FirearmController.RegisterShot));
#endif
    }

#if SPT5_IL2CPP
    [PatchPostfix]
    public static void PatchPostfix(Shot shot)
    {
        // FirearmController.RegisterShot is an empty shared native body in EFT
        // 48982. Observe the unique ballistic insertion after a real shot exists.
        if (shot == null || shot.Parent != null) return;
        var player = shot.Player?.iPlayer?.TryCast<Player>();
        GameWorldComponent.Instance?.RegisterShot(player, shot, shot.Weapon);
    }
#else
    [PatchPrefix]
    public static void PatchPrefix(Player ____player, Item weapon, Shot shot)
    {
        var player = ____player;
        GameWorldComponent.Instance?.RegisterShot(player, shot, weapon);
    }
#endif
}
