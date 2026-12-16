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
    private IFikaBridge? _bridge;
    private ManualLogSource? _logger;
    private bool _started;

    internal void Start(bool fikaPresent, bool legacyPresent, ManualLogSource log)
    {
        if (_started || !fikaPresent)
        {
            return;
        }
        _started = true;
        if (legacyPresent)
        {
            log.LogWarning("SAIN is using the old Fika plugin. Remove SAIN.Fika.Doors.dll to use built-in sync.");
            return;
        }

        _logger = log;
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
            _bridge = (IFikaBridge)Activator.CreateInstance(type)!;
            _bridge.Initialize(log);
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
        if (_bridge == null)
        {
            return;
        }
        try
        {
            _bridge.Update();
        }
        catch (Exception ex)
        {
            Dispose();
            _logger?.LogError("SAIN stopped Fika sync after an update failure: " + ex);
        }
    }

    public void Dispose()
    {
        var current = _bridge;
        _bridge = null;
        try
        {
            current?.Dispose();
        }
        catch (Exception ex)
        {
            _logger?.LogError("SAIN could not fully stop Fika sync: " + ex);
        }
    }
}
