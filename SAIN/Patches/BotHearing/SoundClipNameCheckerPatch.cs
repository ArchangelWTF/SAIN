using System.Reflection;
using EFT;
using HarmonyLib;
using SAIN.Components;
using SAIN.Components.Helpers;

namespace SAIN.Patches.BotHearing;

/// <summary>
/// This patch hooks into the base sound player and passes certain events on to SAIN to use as hearing for bots
/// </summary>
public class SoundClipNameCheckerPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BaseSoundPlayer), nameof(BaseSoundPlayer.SoundEventHandler));
    }

    [PatchPrefix]
#if SPT5_IL2CPP
    public static void PatchPrefix(string soundName, BaseSoundPlayer __instance)
    {
        var bridge = __instance.playersBridge;
#else
    public static void PatchPrefix(string soundName, BaseSoundPlayer.IObserverToPlayerBridge ___playersBridge)
    {
        var bridge = ___playersBridge;
#endif
        if (BotManagerComponent.Instance != null && bridge != null)
        {
#if SPT5_IL2CPP
            Player player = bridge.iPlayer?.TryCast<Player>();
#else
            Player player = bridge.iPlayer as Player;
#endif
            SAINSoundTypeHandler.AISoundFileChecker(soundName, player);
        }
    }
}
