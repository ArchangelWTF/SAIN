using SAIN.Preset.Shared.Models;
using SPTarkov.DI.Annotations;

namespace SAINServerMod.Services;

public sealed record ClientStartup(
    Guid Launch,
    Guid Module,
    string Version,
    string Provider,
    string Step,
    string? Error,
    DateTime ReceivedUtc
);

[Injectable(InjectionType.Singleton)]
public sealed class TacticalStartupReports
{
    private const int Capacity = 32;
    private readonly Dictionary<(string Session, Guid Launch), ClientStartup> _reports = [];
    private readonly object _gate = new();

    public bool Receive(string session, TacticalStartupReport? report, DateTime now)
    {
        if (
            string.IsNullOrWhiteSpace(session)
            || session.Length > 128
            || session.All(c => c == '0')
            || report is not { Schema: 1 }
            || report.Launch == Guid.Empty
            || report.Module == Guid.Empty
            || string.IsNullOrWhiteSpace(report.Version)
            || report.Version.Length > 100
            || report.Error?.Length > 120
            || report.Provider is not ("native" or "off" or "standalone" or "startup-incomplete" or "integration-failed")
            || report.Step
                is not (
                    "patch-manager"
                    or "presets"
                    or "core-settings"
                    or "bot-exclusions"
                    or "client-configuration"
                    or "patches"
                    or "brain-layers"
                    or "complete"
                )
        )
        {
            return false;
        }

        bool startupFinished = report.Step == "complete";
        if (startupFinished != (report.Provider != "startup-incomplete"))
        {
            return false;
        }

        var key = (session, report.Launch);
        lock (_gate)
        {
            Expire(now);
            if (_reports.ContainsKey(key))
            {
                return true;
            }

            if (_reports.Count >= Capacity)
            {
                _reports.Remove(_reports.MinBy(pair => pair.Value.ReceivedUtc).Key);
            }

            _reports.Add(key, new(report.Launch, report.Module, report.Version, report.Provider, report.Step, report.Error, now));
            return true;
        }
    }

    public ClientStartup[] Read(DateTime now)
    {
        lock (_gate)
        {
            Expire(now);
            return _reports.Values.OrderByDescending(row => row.ReceivedUtc).ToArray();
        }
    }

    private void Expire(DateTime now)
    {
        foreach (var pair in _reports.Where(row => now - row.Value.ReceivedUtc >= TimeSpan.FromDays(1)).ToArray())
        {
            _reports.Remove(pair.Key);
        }
    }
}
