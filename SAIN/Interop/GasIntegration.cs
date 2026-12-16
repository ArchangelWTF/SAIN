using System;
using EFT;
using HarmonyLib;
using SAIN.Components;
using UnityEngine;

namespace SAIN.Interop;

internal static class GasIntegration
{
    internal static readonly ManimalGasBridge Provider = new();
    private static Harmony _hooks;
    private static GameWorldComponent _owner;

    internal static void Start()
    {
        if (_hooks != null || !Provider.Discover())
        {
            return;
        }

        try
        {
            _hooks = new Harmony("me.sol.sain.manimal-integration");
            Provider.Hook(_hooks);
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

        if (!ReferenceEquals(current, _owner))
        {
            Provider.Clear();
            _owner = current;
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
        if (!ReferenceEquals(world, _owner))
        {
            return;
        }

        Provider.Clear();
        _owner = null;
    }

    internal static void Stop()
    {
        EndRaid(_owner);
        Provider.Ready = false;
        if (_hooks != null)
        {
            _hooks.UnpatchSelf();
        }

        _hooks = null;
    }
}
