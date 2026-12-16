using BepInEx;
using HarmonyLib;
using System;
using System.IO;
using System.Reflection;

namespace LocalTiming;

// Standalone development plugin. No runtime dependency from the SAIN release.
[BepInPlugin("local.sain.raidtiming", "Local SAIN frame timings", "1.0.1")]
[BepInDependency("me.sol.sain")]
public sealed class RaidTimingPlugin : BaseUnityPlugin
{
    private readonly Harmony lifetime = new("local.sain.raidtiming.lifetime");
    private static string requested;
    private string current;
    private Assembly assembly;
    private FrameProbes capture;

    private void Awake()
    {
        try
        {
            var owner = AccessTools.TypeByName("SAIN.Components.RaidCpuCapture");
            if (owner == null) { Logger.LogWarning("No compatible SAIN CPU recorder"); return; }
            assembly = owner.Assembly;
            lifetime.Patch(AccessTools.Method(owner, "Dispose"),
                postfix: new HarmonyMethod(typeof(RaidTimingPlugin), nameof(End)));
            lifetime.Patch(AccessTools.Method(owner, "Tick"),
                postfix: new HarmonyMethod(typeof(RaidTimingPlugin), nameof(Request)));
        }
        catch (Exception e) { Logger.LogWarning(e.GetBaseException().Message); }
    }

    private static void Request(bool __0, string __1) => requested = __0 ? __1 : null;
    private static void End() => requested = null;

    // Never patch or unpatch a callback from inside the timed SAIN call tree.
    private void LateUpdate()
    {
        if (current != requested)
        {
            Close();
            current = requested;
            if (string.IsNullOrEmpty(current) || !Guid.TryParse(current, out var raid)) return;
            try
            {
                string folder = Path.Combine(Paths.BepInExRootPath, "SAIN", "Performance",
                    raid.ToString("N") + "-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(folder);
                capture = new FrameProbes();
                capture.Start(assembly, folder);
                Logger.LogInfo("SAIN frame samples: " + folder);
            }
            catch (Exception e) { Logger.LogWarning(e.GetBaseException().Message); Close(); }
        }
        capture?.RenderedFrame();
        if (capture?.Failure is Exception failure) { Logger.LogWarning(failure.Message); Close(); }
    }

    private void Close()
    {
        try { capture?.Dispose(); }
        catch (Exception e) { Logger.LogWarning(e.GetBaseException().Message); }
        capture = null;
    }

    private void OnDestroy()
    {
        Close();
        lifetime.UnpatchSelf();
    }
}
