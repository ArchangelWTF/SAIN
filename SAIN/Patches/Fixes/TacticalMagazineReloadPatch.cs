using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using EFT.InventoryLogic;
using HarmonyLib;
using SPT.Reflection.Patching;
using UnityEngine;

namespace SAIN.Patches;

public sealed class TacticalMagazineReloadPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotReload), nameof(BotReload.ReloadMagazine));
    }

    // Redirect only the call inside BotReload. Preserve its original callback, timers, speech and bookkeeping.
    [PatchTranspiler]
    private static IEnumerable<CodeInstruction> RouteQuickReload(IEnumerable<CodeInstruction> instructions)
    {
        // BotReload.ShootController is an interface. Its callvirt operand is NOT the
        // concrete Player.FirearmController method, even when that is the runtime instance.
        var list = new List<CodeInstruction>(instructions);
        var original = AccessTools.Method(
            typeof(IFirearmHandsController),
            nameof(IFirearmHandsController.ReloadMag),
            new[] { typeof(Magazine), typeof(ItemAddress), typeof(Callback) }
        );
        int matches = 0;
        foreach (var i in list)
        {
            if (i.Calls(original))
            {
                matches++;
            }
        }

        if (matches != 1)
        {
            throw new InvalidOperationException(
                "W04 expected one IFirearmHandsController.ReloadMag call in BotReload.ReloadMagazine; found " + matches
            );
        }

        foreach (var i in list)
        {
            if (!i.Calls(original))
            {
                yield return i;
                continue;
            }

            var owner = new CodeInstruction(i) { opcode = OpCodes.Ldarg_0, operand = null };
            yield return owner;
            yield return new CodeInstruction(
                OpCodes.Call,
                AccessTools.Method(typeof(TacticalMagazineReloadPatch), nameof(DispatchMagazineReload))
            );
        }
    }

    private static void DispatchMagazineReload(
        IFirearmHandsController controller,
        Magazine magazine,
        ItemAddress address,
        Callback callback,
        BotReload reload
    )
    {
        if (
            controller is not Player.FirearmController firearm
            || reload?._owner == null
            || firearm.Blindfire
            || !firearm.CanStartReload()
            || firearm.IsHandsProcessing()
            || !SAINEnableClass.GetSAIN(reload._owner.ProfileId, out var bot)
            || bot?.Info?.WeaponInfo == null
            || !bot.Info.WeaponInfo.GetMagazineRecovery().BeginEmergency(firearm.Item, magazine)
        )
        {
            controller.ReloadMag(magazine, address, callback);
            return;
        }

        bool delivered = false;
        Callback complete = result =>
        {
            if (delivered)
            {
                return;
            }

            delivered = true;
            callback?.Invoke(result);
        };
        try
        {
            firearm.QuickReloadMag(magazine, complete);
        }
        catch (Exception ex)
        {
            if (!delivered)
            {
                complete.Fail(ex.Message);
            }

            Logger.LogWarning("Emergency magazine reload failed: " + ex.Message);
        }
    }
}

public sealed class TacticalMagazineDropPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(
            typeof(EFT.GameWorld),
            nameof(EFT.GameWorld.ThrowItem),
            new[]
            {
                typeof(Item),
                typeof(IPlayer),
                typeof(Vector3),
                typeof(Quaternion),
                typeof(Vector3),
                typeof(Vector3),
                typeof(bool),
                typeof(bool),
                typeof(float),
            }
        );
    }

    [PatchPostfix]
    private static void Observe(Item item, IPlayer player, LootItem __result)
    {
        if (item is Magazine && player != null && __result != null && SAINEnableClass.GetSAIN(player.ProfileId, out var bot))
        {
            bot?.Info?.WeaponInfo?.DiscardedMagazine?.ObserveDrop(item, __result);
        }
    }
}
