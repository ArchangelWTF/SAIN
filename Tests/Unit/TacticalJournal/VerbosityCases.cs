using System.Text.Json;
using SAIN.Components;
using SAIN.Preset.Shared.GlobalSettings.Categories.General;

internal static class VerbosityCases
{
    internal static void Verify(BotComponent bot)
    {
        var root = Directory.CreateTempSubdirectory("sain-levels-");
        var previousRoot = BepInEx.Paths.BepInExRootPath;
        BepInEx.Paths.BepInExRootPath = root.FullName;
        var settings = SAIN.SAINPlugin.LoadedPreset.GlobalSettings.General;
        try
        {
            foreach (bool quiet in new[] { true, false })
            foreach (var level in Enum.GetValues<DiagnosticLogLevel>())
            {
                settings.QuietLogging = quiet;
                settings.LogLevel = level;
                settings.WriteTacticalJournal = true;
                using var journal = new TacticalRaidJournal();
                var observed = new List<string>();
                journal.Observed += e => observed.Add(e.Stage);
                journal.UpdateLocation("factory4_day");
                journal.Record(bot, "combat", "shot");
                journal.Record(bot, "decision", "rejected", "Cover", feature: "A02", data: "unreachable");
                bool debug = !quiet && level == DiagnosticLogLevel.Debug;
                if (journal.Sample(bot.ProfileId, "A02") != debug || journal.Sample(bot.ProfileId, "A02"))
                    throw new Exception($"Sampling gate failed for {quiet}/{level}");
                journal.Detail(bot, "X-OPEN", "settled", new { seconds = 0.75f });
                if (debug)
                {
                    var cycle = new object[1];
                    cycle[0] = cycle;
                    journal.Detail(bot, "test", "invalid-payload", cycle);
                }
                journal.Fault(bot, new { module = "test" });
                journal.Dispose();
                var path = Path.Combine(root.FullName, "SAIN", "TacticalJournal", journal.Raid + ".jsonl");
                var rows = File.ReadLines(path).Select(line => JsonSerializer.Deserialize<JsonElement>(line)).ToArray();
                var stages = rows.Select(row => row.TryGetProperty("stage", out var boundary) ? boundary.GetString()
                    : row.GetProperty("Stage").GetString()).ToArray();
                if (stages.First() != "raid-start" || stages.Last() != "diagnostics-end" || !stages.Contains("summary")
                    || !stages.Contains("module-fault") || !stages.Contains("configuration")
                    || stages.Contains("shot") != (!quiet && level != DiagnosticLogLevel.Warnings)
                    || stages.Contains("rejected") != debug || stages.Contains("settled") != debug
                    || !observed.SequenceEqual(new[] { "shot", "rejected" }))
                    throw new Exception($"Journal or observer filter failed for {quiet}/{level}");
                if (debug && (rows.Single(row => row.TryGetProperty("Feature", out var f) && f.GetString() == "X-OPEN")
                    .GetProperty("Data").GetProperty("seconds").GetSingle() != 0.75f
                    || rows.Single(row => row.TryGetProperty("droppedPayloads", out _)).GetProperty("droppedPayloads").GetInt32() != 1))
                    throw new Exception("Lost the structured detail or failed to isolate a bad entry");
            }
            using (var live = new TacticalRaidJournal())
            {
                settings.QuietLogging = true;
                live.UpdateLocation("factory4_day");
                live.Record(bot, "combat", "quiet-shot");
                settings.QuietLogging = false;
                live.UpdateLocation("factory4_day");
                live.Record(bot, "combat", "debug-shot");
                settings.LogLevel = DiagnosticLogLevel.Info;
                live.UpdateLocation("factory4_day");
                live.Detail(bot, "test", "info-detail", new { });
                live.Dispose();
                var path = Path.Combine(root.FullName, "SAIN", "TacticalJournal", live.Raid + ".jsonl");
                var rows = File.ReadAllText(path);
                if (rows.Contains("quiet-shot") || rows.Contains("info-detail") || !rows.Contains("debug-shot") ||
                    !rows.Contains("\"level\":\"Info\"") || File.ReadLines(path).Count(line => line.Contains("\"stage\":\"configuration\"")) != 3)
                    throw new Exception("Changing verbosity during a raid must record the configuration and apply it");
            }
            settings.WriteTacticalJournal = false;
            using var disabled = new TacticalRaidJournal();
            int received = 0;
            disabled.Observed += _ => received++;
            disabled.UpdateLocation("factory4_day");
            disabled.Record(bot, "combat", "shot");
            disabled.Fault(bot, new { module = "test" });
            disabled.Dispose();
            if (received != 1 || Directory.GetFiles(root.FullName, "*.jsonl", SearchOption.AllDirectories).Length != 7)
                throw new Exception("An external observer must not create a local file");
        }
        finally
        {
            settings.QuietLogging = false;
            settings.LogLevel = DiagnosticLogLevel.Debug;
            settings.WriteTacticalJournal = false;
            BepInEx.Paths.BepInExRootPath = previousRoot;
            root.Delete(true);
        }
        Console.WriteLine("All six quiet/level combinations, local writer off, observer independence and invalid payload isolation passed.");
    }
}
