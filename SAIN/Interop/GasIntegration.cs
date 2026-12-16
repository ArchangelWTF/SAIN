using System;
using EFT;
using HarmonyLib;
using SAIN.Components;
using UnityEngine;

namespace SAIN.Interop;

internal static class GasIntegration
{
    internal static readonly ManimalGasBridge Provider = new();
    private static Harmony hooks;
    private static GameWorldComponent owner;

    internal static void Start()
    {
        if (hooks != null || !Provider.Discover())
        {
            return;
        }
        try
        {
            hooks = new Harmony("me.sol.sain.manimal-integration");
            Provider.Hook(hooks);
        }
        catch (Exception error)
        {
            Disable(error);
            Stop();
        }
    }

    internal static void GasCloudCreated(Component __instance)
    {
        Register(__instance, false, null);
    }

    internal static void GasEmitterCreated(Component __result, SmokeGrenade __0)
    {
        Register(__result, true, __0);
    }

    private static void Register(Component component, bool volume, SmokeGrenade grenade)
    {
        var current = GameWorldComponent.Instance;
        if (!Provider.Ready || current == null)
        {
            return;
        }
        if (!ReferenceEquals(current, owner))
        {
            Provider.Clear();
            owner = current;
        }
        try
        {
            Provider.Add(component, volume, grenade);
        }
        catch (Exception error)
        {
            Disable(error);
        }
    }

    internal static bool Owns(Grenade grenade)
    {
        if (!Provider.Ready || !Provider.HasTrackedVolumes || grenade is not SmokeGrenade)
        {
            return false;
        }
        try
        {
            return Provider.Owns(grenade);
        }
        catch (Exception error)
        {
            Disable(error);
            return false;
        }
    }

    internal static void Disable(Exception error)
    {
        Provider.Ready = false;
        Provider.Clear();
        Logger.LogWarning("SAIN gas integration disabled: " + error.GetBaseException().Message);
    }

    internal static void EndRaid(GameWorldComponent world)
    {
        if (!ReferenceEquals(world, owner))
        {
            return;
        }
        Provider.Clear();
        owner = null;
    }

    internal static void Stop()
    {
        EndRaid(owner);
        Provider.Ready = false;
        if (hooks != null)
        {
            hooks.UnpatchSelf();
        }
        hooks = null;
    }
}
