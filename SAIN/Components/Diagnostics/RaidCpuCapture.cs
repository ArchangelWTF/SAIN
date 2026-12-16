using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Newtonsoft.Json;

namespace SAIN.Components;

// The owner calls Tick from Unity's world update. Sampling itself runs outside the game.
internal sealed class RaidCpuCapture : IDisposable
{
    private StreamWriter _output;
    private bool _failed;

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    internal void Tick(bool enabled, string raid)
    {
        if (!enabled)
        {
            if (_output != null)
            {
                Dispose();
            }

            return;
        }

        if (_output != null || _failed)
        {
            return;
        }

        try
        {
            var directory = Path.Combine(BepInEx.Paths.BepInExRootPath, "SAIN", "Performance");
            Directory.CreateDirectory(directory);
            // Capture can be disabled and enabled again during one raid.
            var file = Path.Combine(directory, raid + "-" + Guid.NewGuid().ToString("N") + ".jsonl");
            _output = new StreamWriter(new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.Read));
            using var process = Process.GetCurrentProcess();
            _output.WriteLine(
                JsonConvert.SerializeObject(
                    new
                    {
                        stage = "performance-start",
                        session = raid,
                        utc = DateTime.UtcNow,
                        realtime = UnityEngine.Time.realtimeSinceStartup,
                        processId = process.Id,
                        mainThreadId = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? GetCurrentThreadId() : 0u,
                    }
                )
            );
            _output.Flush();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _failed = true;
            CloseWriter();
            Logger.LogWarning("SAIN CPU capture: " + ex.Message);
        }
    }

    private void CloseWriter()
    {
        var writer = _output;
        _output = null;
        try
        {
            writer?.Dispose();
        }
        catch (IOException ex)
        {
            Logger.LogWarning("SAIN CPU capture: " + ex.Message);
        }
    }

    public void Dispose()
    {
        if (_output == null)
        {
            return;
        }

        try
        {
            _output.WriteLine("{\"stage\":\"performance-end\"}");
        }
        catch (IOException ex)
        {
            Logger.LogWarning("SAIN CPU capture: " + ex.Message);
        }
        finally
        {
            CloseWriter();
        }
    }
}
