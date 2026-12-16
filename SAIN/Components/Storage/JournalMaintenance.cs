using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace RaidDiagnostics;

internal static class JournalMaintenance
{
    private static readonly object _gate = new();
    private static CancellationTokenSource _running;
    private static int _worlds;
    private static string _pendingDirectory;

    internal static void EnterRaid()
    {
        lock (_gate)
        {
            _worlds++;
            _running?.Cancel();
        }
    }

    internal static void ExitRaid(string writtenDirectory)
    {
        lock (_gate)
        {
            if (writtenDirectory != null)
            {
                _pendingDirectory = writtenDirectory;
            }

            if (--_worlds != 0)
            {
                return;
            }

            StartIfIdle();
        }
    }

    private static void StartIfIdle()
    {
        if (_running != null || _pendingDirectory == null || _worlds != 0)
        {
            return;
        }

        var directory = _pendingDirectory;
        _pendingDirectory = null;
        var source = _running = new CancellationTokenSource();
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
                lock (_gate)
                {
                    if (source.IsCancellationRequested)
                    {
                        _pendingDirectory ??= directory;
                    }

                    _running = null;
                    source.Dispose();
                    StartIfIdle();
                }
            }
        });
    }
}
