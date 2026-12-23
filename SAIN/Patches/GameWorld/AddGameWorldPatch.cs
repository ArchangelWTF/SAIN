using System;
using System.Reflection;
using EFT;
using HarmonyLib;
using SAIN.Components;
using UnityEngine;

namespace SAIN.Patches.GameWorld;

/// <summary>
/// This patch makes sure that whenever a new game is ran, various required components from SAIN are also initialized
/// </summary>
public class AddGameWorldPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(GameWorldUnityTickListener), nameof(GameWorldUnityTickListener.Create));
    }

    [PatchPostfix]
    public static void PatchPostfix(GameObject gameObject, EFT.GameWorld gameWorld)
    {
        EnsureInitialized(gameWorld);
    }

    // IL2CPP can inline the tick-listener factory. BotsController.Init also calls
    // this before spawning bots; both paths must share one world instance.
    internal static GameWorldComponent EnsureInitialized(EFT.GameWorld gameWorld)
    {
        if (gameWorld == null)
            return null;
#if SPT5_IL2CPP
        if (gameWorld.TryCast<HideoutGameWorld>() != null)
#else
        if (gameWorld is HideoutGameWorld)
#endif
        {
            return null;
        }

        if (ModDetection.ProjectFikaLoaded && ModDetection.FikaInterop.IsClient())
        {
            Logger.LogInfo("Skipping SAIN gameworld initialization - player is a fika client");
            return null;
        }

        try
        {
            if (GameWorldComponent.Instance != null)
            {
                if (GameWorldComponent.Instance.GameWorld == gameWorld)
                    return GameWorldComponent.Instance;
                Logger.LogWarning($"Old SAIN Gameworld is not null! Destroying...");
                GameWorldComponent.Instance.DestroyComponent();
            }
            GameWorldComponent gameWorldComponent = gameWorld.gameObject.AddComponent<GameWorldComponent>();
            BotManagerComponent botController = gameWorld.gameObject.AddComponent<BotManagerComponent>();
            gameWorldComponent.Init(gameWorld, botController);
            botController.Activate(gameWorldComponent);
            return gameWorldComponent;
        }
        catch (Exception ex)
        {
            Logger.LogError($" SAIN Init Gameworld Error: {ex}");
            GameWorldComponent.Instance?.DestroyComponent();
            return null;
        }
    }
}
