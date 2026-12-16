#nullable enable
using System;
using System.IO;
using System.Reflection;
using BepInEx.Logging;

namespace SAIN.Interop;

public interface IFikaBridge : IDisposable
{
    void Initialize(ManualLogSource logger);
    void Update();
}

// Only the embedded assembly references Fika types. Solo clients never load it.
internal sealed class EmbeddedFika : IDisposable
{
    private IFikaBridge? bridge;
    private ManualLogSource? logger;
    private bool started;

    internal void Start(bool fikaPresent, bool legacyPresent, ManualLogSource log)
    {
        if (started || !fikaPresent)
        {
            return;
        }
        started = true;
        if (legacyPresent)
        {
            log.LogWarning("SAIN is using the old Fika plugin. Remove SAIN.Fika.Doors.dll to use built-in sync.");
            return;
        }

        logger = log;
        try
        {
            const string resource = "SAIN.Fika.Integration.dll";
            using var stream =
                typeof(EmbeddedFika).Assembly.GetManifestResourceStream(resource)
                ?? throw new InvalidOperationException("Missing " + resource);
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            var assembly = Assembly.Load(buffer.ToArray());
            var type = assembly.GetType("SAIN.FikaInterop.DoorBridge", throwOnError: true)!;
            bridge = (IFikaBridge)Activator.CreateInstance(type)!;
            bridge.Initialize(log);
            log.LogInfo("SAIN embedded Fika integration active.");
        }
        catch (Exception ex)
        {
            Dispose();
            log.LogError("SAIN could not initialize Fika sync: " + ex);
        }
    }

    internal void Update()
    {
        if (bridge == null)
        {
            return;
        }
        try
        {
            bridge.Update();
        }
        catch (Exception ex)
        {
            Dispose();
            logger?.LogError("SAIN stopped Fika sync after an update failure: " + ex);
        }
    }

    public void Dispose()
    {
        var current = bridge;
        bridge = null;
        try
        {
            current?.Dispose();
        }
        catch (Exception ex)
        {
            logger?.LogError("SAIN could not fully stop Fika sync: " + ex);
        }
    }
}
