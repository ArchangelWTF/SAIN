using System.Reflection;
using EFT;
using EFT.Interactive;
using HarmonyLib;
using SAIN.Components;
using SAIN.Preset.Shared.Enums;
using UnityEngine;

namespace SAIN.Patches.BotHearing;

// This set of patches are all for allowing bots to hear various sounds
// If they are in this file they have all been tested on Fika and work as intended for both host and clients
// As well as just working on base SPT

public class TreeSoundPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(TreeInteractive), nameof(TreeInteractive.PlaySoundBank));
    }

    [PatchPostfix]
#if SPT5_IL2CPP
    public static void Patch(TreeInteractive __instance, Vector3 soundPosition, TreeInteractive.BushSoundState state)
    {
        IObserverToPlayerBridge player = state?.Player;
        SoundBank soundBank = __instance._soundBank;
#else
    public static void Patch(Vector3 soundPosition, BetterSource source, IObserverToPlayerBridge player, SoundBank ____soundBank)
    {
        SoundBank soundBank = ____soundBank;
#endif
        if (player?.iPlayer != null)
        {
            float baseRange = 50f;

            if (soundBank != null)
            {
                baseRange = soundBank.Rolloff * player.SoundRadius * 0.8f;
            }

            BotManagerComponent.Instance?.BotHearing.PlayAISound(
                player.iPlayer.ProfileId,
                SAINSoundType.Bush,
                soundPosition,
                baseRange,
                1f
            );
        }
    }
}

public class DoorSoundPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(Door), nameof(Door.Interact), [typeof(InteractionResult)]);
    }

    [PatchPrefix]
    public static void PatchPrefix(Door __instance, InteractionResult interactionResult)
    {
        switch (interactionResult.InteractionType)
        {
            case EInteractionType.Open:
                float baseRange = SAINPlugin.LoadedPreset.GlobalSettings.Hearing.DOOR_OPEN_SOUND_RANGE;
                BotManagerComponent.Instance?.BotHearing.PlayAISound(
                    __instance.InteractingPlayer.ProfileId,
                    SAINSoundType.Door,
                    __instance.InteractingPlayer.Position,
                    baseRange,
                    1f
                );
                break;
        }
    }
}

public class DoorBreachSoundPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(MovementContext), nameof(MovementContext.PlayBreachSound));
    }

    [PatchPrefix]
#if SPT5_IL2CPP
    public static void PatchPrefix(MovementContext __instance)
    {
        Player player = __instance._player;
#else
    public static void PatchPrefix(Player ____player)
    {
        Player player = ____player;
#endif
        if (player == null) return;
        float baseRange = SAINPlugin.LoadedPreset.GlobalSettings.Hearing.DOOR_KICK_SOUND_RANGE;
        BotManagerComponent.Instance?.BotHearing.PlayAISound(player.ProfileId, SAINSoundType.Door, player.Position, baseRange, 1f);
    }
}

public class DryShotPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(Player.FirearmController), nameof(Player.FirearmController.DryShot));
    }

    [PatchPrefix]
#if SPT5_IL2CPP
    public static void PatchPrefix(Player.FirearmController __instance)
    {
        Player player = __instance._player;
#else
    public static void PatchPrefix(Player ____player)
    {
        Player player = ____player;
#endif
        if (player == null) return;
        float baseRange = SAINPlugin.LoadedPreset.GlobalSettings.Hearing.BaseSoundRange_DryFire;
        BotManagerComponent.Instance?.BotHearing.PlayAISound(
            player.ProfileId,
            SAINSoundType.DryFire,
            player.WeaponRoot.position,
            baseRange,
            1f
        );
    }
}

public class PlaySwitchHeadlightSoundPatch : ModulePatch
{
    // Taken from the Player class, this never changes
    private static Vector3 _speechLocalPosition = new(0f, 1.2f, 0f);

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(Player.FirearmController), nameof(Player.FirearmController.SetLightsState));
    }

    [PatchPostfix]
#if SPT5_IL2CPP
    public static void PatchPostfix(ref bool __result, Player.FirearmController __instance)
    {
        Player player = __instance._player;
#else
    public static void PatchPostfix(ref bool __result, Player ____player)
    {
        Player player = ____player;
#endif
        if (__result && player != null)
        {
            BotManagerComponent.Instance?.BotHearing.PlayAISound(
                player.ProfileId,
                SAINSoundType.GearSound,
                player.Position + _speechLocalPosition,
                10f,
                1f
            );
        }
    }
}

public class LootingSoundPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(LootableContainer), nameof(LootableContainer.Interact), [typeof(InteractionResult)]);
    }

    [PatchPostfix]
    public static void PatchPostfix(LootableContainer __instance, InteractionResult interactionResult)
    {
        switch (interactionResult.InteractionType)
        {
            case EInteractionType.Open:
                float baseRange = SAINPlugin.LoadedPreset.GlobalSettings.Hearing.BaseSoundRange_Looting;
                BotManagerComponent.Instance?.BotHearing.PlayAISound(
                    __instance.InteractingPlayer.ProfileId,
                    SAINSoundType.Looting,
                    __instance.InteractingPlayer.Position,
                    baseRange,
                    1f
                );
                break;
        }
    }
}

public class AimSoundPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(Player.FirearmController), nameof(Player.FirearmController.PlayAimingSound));
    }

    [PatchPrefix]
#if SPT5_IL2CPP
    public static void PatchPrefix(Player.FirearmController __instance)
    {
        Player player = __instance._player;
#else
    public static void PatchPrefix(Player.FirearmController __instance, Player ____player)
    {
        Player player = ____player;
#endif
        if (player == null) return;
        float baseRange = SAINPlugin.LoadedPreset.GlobalSettings.Hearing.BaseSoundRange_AimingandGearRattle;
        BotManagerComponent.Instance?.BotHearing.PlayAISound(
            player.ProfileId,
            SAINSoundType.GearSound,
            player.Position,
            baseRange,
            __instance.CalculateAimingSoundVolume()
        );
    }
}
