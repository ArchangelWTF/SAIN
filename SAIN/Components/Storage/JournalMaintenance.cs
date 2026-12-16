using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace RaidDiagnostics;

internal static class JournalMaintenance
{
    private static readonly object Gate = new();
    private static CancellationTokenSource running;
    private static int worlds;
    private static string pendingDirectory;

    internal static void EnterRaid()
    {
        lock (Gate)
        {
            worlds++;
            running?.Cancel();
        }
    }

    internal static void ExitRaid(string writtenDirectory)
    {
        lock (Gate)
        {
            if (writtenDirectory != null)
            {
                pendingDirectory = writtenDirectory;
            }
            if (--worlds != 0)
            {
                return;
            }
            StartIfIdle();
        }
    }

    private static void StartIfIdle()
    {
        if (running != null || pendingDirectory == null || worlds != 0)
        {
            return;
        }
        var directory = pendingDirectory;
        pendingDirectory = null;
        var source = running = new CancellationTokenSource();
        Task.Run(() =>
        {
            try
            {
                if (Directory.Exists(directory))
                {
                    foreach (var warning in new RaidLogRetention(directory).Run(source.Token).Warnings)
                    {
                        SAIN.Logger.LogWarning("SAIN journal retention: " + warning);
                    }
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                SAIN.Logger.LogWarning("SAIN journal retention: " + ex.Message);
            }
            finally
            {
                lock (Gate)
                {
                    if (source.IsCancellationRequested)
                    {
                        pendingDirectory ??= directory;
                    }
                    running = null;
                    source.Dispose();
                    StartIfIdle();
                }
            }
        });
    }
}
