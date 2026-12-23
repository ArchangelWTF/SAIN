using System.Reflection;
using EFT.InventoryLogic;
using HarmonyLib;
using SAIN.Components;
using SAIN.Preset.Shared.GlobalSettings;

namespace SAIN.Patches.Shoot.Grenades;

public class SetGrenadePatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotGrenadeController), nameof(BotGrenadeController.SetThrowParams));
    }

    [PatchPostfix]
    public static void Patch(ThrowWeap potentialGrenade, BotGrenadeController __instance)
    {
        if (potentialGrenade == null)
        {
            return;
        }
        if (!BotManagerComponent.Instance.GetSAIN(__instance._owner, out var botComponent))
        {
            return;
        }
        //__instance.Mass = potentialGrenade.Weight;
        botComponent.Grenade.MyGrenade = potentialGrenade;
    }
}

public class ResetGrenadePatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotGrenadeController), nameof(BotGrenadeController.CheckGrenade));
    }

    [PatchPostfix]
    public static void Patch(BotGrenadeController __instance)
    {
        if (!BotManagerComponent.Instance.GetSAIN(__instance._owner, out var botComponent))
        {
            return;
        }
        botComponent.Grenade.MyGrenade = __instance.grenade;
    }
}

public class DisableGrenadesPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
#if SPT5_IL2CPP
        return AccessTools.Method(typeof(BotGrenadeController), nameof(BotGrenadeController.DoThrow));
#else
        return AccessTools.PropertyGetter(typeof(BotGrenadeController), nameof(BotGrenadeController.HaveGrenade));
#endif
    }

#if SPT5_IL2CPP
    [PatchPrefix]
    public static bool BeforeThrow(BotGrenadeController __instance, ref bool __result)
    {
        bool allowed = true;
        Patch(__instance, ref allowed);
        if (!allowed) __result = false;
        return allowed;
    }
#else
    [PatchPostfix]
#endif
    public static void Patch(BotGrenadeController __instance, ref bool __result)
    {
        if (!__result)
        {
            return;
        }

        var settings = GlobalSettingsClass.Instance.General;
        if (!settings.BotsUseGrenades)
        {
            __result = false;
            return;
        }

        if (SAINEnableClass.GetSAIN(__instance._owner.ProfileId, out BotComponent bot))
        {
            if (!bot.Info.FileSettings.Core.CanGrenade)
            {
                __result = false;
                return;
            }

            var goalEnemy = bot.EnemyController.GoalEnemy;
            if (goalEnemy == null)
            {
                __result = false;
                return;
            }

            if (!settings.BotVsBotGrenade && goalEnemy.IsAI)
            {
                __result = false;
            }
        }
    }
}
