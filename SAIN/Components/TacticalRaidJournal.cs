using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using SAIN.Preset.Shared.GlobalSettings.Categories.General;
using UnityEngine;

namespace SAIN.Components;

// One writer belongs to one raid. Diagnostics do not own a bot or change its decisions.
public sealed class TacticalRaidJournal : IDisposable
{
    public readonly struct Entry(
        string raid,
        int sequence,
        float time,
        string actor,
        string target,
        string kind,
        string stage,
        string detail,
        float value,
        string feature = null,
        string action = null,
        object data = null
    )
    {
        // Preserve the published constructor for observers compiled against earlier builds.
        public Entry(
            string raid,
            int sequence,
            float time,
            string actor,
            string target,
            string kind,
            string stage,
            string detail,
            float value,
            string feature,
            string action
        )
            : this(raid, sequence, time, actor, target, kind, stage, detail, value, feature, action, null) { }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public object Data { get; } = data;

        // Keep the native payload for in-process observers. On disk, use the
        // existing draw contract so deployed Observatory readers need no upgrade.
        private bool IsChoiceDraw
        {
            get { return Kind == "draw" && Feature is "A04" or "A05"; }
        }

        public bool ShouldSerializeData()
        {
            return !IsChoiceDraw;
        }

        [JsonProperty("mixing", NullValueHandling = NullValueHandling.Ignore)]
        private object ChoiceDraw
        {
            get
            {
                return !IsChoiceDraw ? null
                    : Feature == "A05" ? new { mistake = Data }
                    : Data;
            }
        }

        public string Raid { get; } = raid;
        public int Sequence { get; } = sequence;
        public float Time { get; } = time;
        public float Realtime { get; } = UnityEngine.Time.realtimeSinceStartup;
        public string Actor { get; } = actor;
        public string Target { get; } = target;
        public string Kind { get; } = kind;
        public string Stage { get; } = stage;
        public string Detail { get; } = detail;
        public float Value { get; } = value;
        public string Feature { get; } = feature;
        public string Action { get; } = action;
    }

    private Action<Entry>[] observers = Array.Empty<Action<Entry>>();

    public event Action<Entry> Observed
    {
        add
        {
            if (value == null || closed)
            {
                return;
            }
            Array.Resize(ref observers, observers.Length + 1);
            observers[observers.Length - 1] = value;
        }
        remove
        {
            int index = Array.LastIndexOf(observers, value);
            if (index < 0)
            {
                return;
            }
            var next = new Action<Entry>[observers.Length - 1];
            Array.Copy(observers, next, index);
            Array.Copy(observers, index + 1, next, index, next.Length - index);
            observers = next;
        }
    }

    public string Raid { get; } = Guid.NewGuid().ToString("N");
    private readonly Dictionary<(string Actor, string Action, string Phase), int> counts = new();
    private StreamWriter output;
    private string writtenDirectory;
    private readonly DateTime startedUtc = DateTime.UtcNow;
    private string map;

    private bool DiskEnabled
    {
        get { return !closed && !failed && SAINPlugin.LoadedPreset?.GlobalSettings.General.WriteTacticalJournal == true; }
    }

    internal bool WritesActions
    {
        get { return DiskEnabled && !Settings.QuietLogging && Settings.LogLevel != DiagnosticLogLevel.Warnings; }
    }

    internal bool WritesDebug
    {
        get { return WritesActions && Settings.LogLevel == DiagnosticLogLevel.Debug; }
    }

    private static GeneralSettings Settings
    {
        get { return SAINPlugin.LoadedPreset?.GlobalSettings.General; }
    }

    private readonly Dictionary<(string Actor, string Feature), float> nextSample = new();
    private readonly Dictionary<string, int> writtenKinds = new();
    private object writtenPreset;
    private object writtenTactics;
    private bool previousQuiet;
    private DiagnosticLogLevel previousLevel;

    // Rate-limit measurements before constructing their payload. Never throttle confirmed actions.
    internal bool Sample(string actor, string feature, float interval = 5f)
    {
        if (!WritesDebug)
        {
            return false;
        }
        float now = Time.time;
        var key = (actor, feature);
        if (nextSample.TryGetValue(key, out float next) && now < next)
        {
            return false;
        }
        nextSample[key] = now + interval;
        return true;
    }

    internal string LocalProfile { get; private set; }

    internal void UpdateLocation(string location, string playerProfileId = null)
    {
        if (closed)
        {
            return;
        }
        if (LocalProfile == null && !string.IsNullOrWhiteSpace(playerProfileId))
        {
            LocalProfile = playerProfileId;
        }
        bool known = !string.IsNullOrWhiteSpace(location) && !string.Equals(location, "unknown", StringComparison.OrdinalIgnoreCase);
        bool changed = known && !string.Equals(location, map, StringComparison.Ordinal);
        if (changed)
        {
            map = location;
        }
        if (!DiskEnabled)
        {
            return;
        }
        if (
            output != null
            && !changed
            && ReferenceEquals(writtenPreset, SAINPlugin.LoadedPreset)
            && ReferenceEquals(writtenTactics, SAIN.Preset.Server.ServerConfigClient.Tactics)
            && previousQuiet == Settings.QuietLogging
            && previousLevel == Settings.LogLevel
        )
        {
            return;
        }
        try
        {
            bool opened = EnsureWriter();
            if (!opened)
            {
                WriteConfigurationIfChanged();
            }
            if (changed && !opened)
            {
                WriteBoundary("raid-location", ++sequence);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            FailWriter(ex);
        }
    }

    private bool EnsureWriter()
    {
        if (output != null)
        {
            return false;
        }
        var directory = Path.Combine(BepInEx.Paths.BepInExRootPath, "SAIN", "TacticalJournal");
        Directory.CreateDirectory(directory);
        output = new StreamWriter(
            new FileStream(Path.Combine(directory, Raid + ".jsonl"), FileMode.CreateNew, FileAccess.Write, FileShare.Read)
        );
        writtenDirectory = directory;
        WriteBoundary("raid-start", 0);
        WriteConfigurationIfChanged();
        return true;
    }

    private void WriteBoundary(string stage, int number)
    {
        output.WriteLine(
            JsonConvert.SerializeObject(
                new
                {
                    schema = 1,
                    producer = "SAIN",
                    session = Raid,
                    sequence = number,
                    stage,
                    map,
                    playerProfileId = LocalProfile,
                    utc = stage == "raid-start" ? startedUtc : DateTime.UtcNow,
                    realtime = Time.realtimeSinceStartup,
                }
            )
        );
        output.Flush();
    }

    private void WriteConfigurationIfChanged()
    {
        var preset = SAINPlugin.LoadedPreset;
        var tactics = SAIN.Preset.Server.ServerConfigClient.Tactics;
        if (
            ReferenceEquals(writtenPreset, preset)
            && ReferenceEquals(writtenTactics, tactics)
            && previousQuiet == Settings.QuietLogging
            && previousLevel == Settings.LogLevel
        )
        {
            return;
        }
        output.WriteLine(
            JsonConvert.SerializeObject(
                new
                {
                    schema = 1,
                    session = Raid,
                    stage = "configuration",
                    utc = DateTime.UtcNow,
                    realtime = Time.realtimeSinceStartup,
                    module = typeof(TacticalRaidJournal).Module.ModuleVersionId,
                    preset = preset.Info?.Name,
                    tacticalPreset = tactics?.Name,
                    quiet = Settings.QuietLogging,
                    level = Settings.LogLevel.ToString(),
                    settings = preset.GlobalSettings,
                }
            )
        );
        output.Flush();
        writtenPreset = preset;
        writtenTactics = tactics;
        previousQuiet = Settings.QuietLogging;
        previousLevel = Settings.LogLevel;
    }

    private void FailWriter(Exception ex)
    {
        failed = true;
        Logger.LogWarning("SAIN tactical journal writer: " + ex.Message);
    }

    public TacticalRaidJournal()
    {
        RaidDiagnostics.JournalMaintenance.EnterRaid();
    }

    private bool closed;
    private bool failed;
    private bool observerFailed;
    private int sequence;
    private int droppedPayloads;
    private float nextFlush;

    internal bool Recording
    {
        get { return !closed && (observers.Length > 0 || WritesActions); }
    }

    public int Count(string actor, string action, string phase)
    {
        return counts.TryGetValue((actor, action, phase), out int value) ? value : 0;
    }

    internal void Record(
        BotComponent bot,
        string kind,
        string stage,
        string detail = "",
        float value = 0f,
        string target = null,
        string feature = null,
        string action = null,
        object data = null
    )
    {
        if (!Recording || bot == null)
        {
            return;
        }
        // A victim's current opponent is not evidence of who killed them.
        if (target == null && (kind != "combat" || stage != "death"))
        {
            target = bot.GoalEnemy?.EnemyProfileId;
        }
        var entry = new Entry(Raid, ++sequence, Time.time, bot.ProfileId, target, kind, stage, detail, value, feature, action, data);
        if (kind == "decision" || kind == "maneuver")
        {
            var key = (entry.Actor, detail, stage);
            counts.TryGetValue(key, out int n);
            counts[key] = n + 1;
        }
        foreach (var observer in observers)
        {
            try
            {
                observer(entry);
            }
            catch (Exception ex)
            {
                if (!observerFailed)
                {
                    Logger.LogWarning("SAIN tactical journal observer: " + ex.Message);
                }
                observerFailed = true;
            }
        }
        if (!WritesActions || (!WritesDebug && kind == "decision" && stage is ("considered" or "eligible" or "rejected")))
        {
            return;
        }
        WriteEntry(entry);
    }

    internal void Detail(BotComponent bot, string feature, string stage, object data, string target = null)
    {
        if (!WritesDebug || bot == null)
        {
            return;
        }
        WriteEntry(new Entry(Raid, ++sequence, Time.time, bot.ProfileId, target, "diagnostic", stage, "", 0f, feature, data: data));
    }

    internal void RaidDetail(string feature, string stage, object data)
    {
        if (WritesDebug)
        {
            WriteEntry(new Entry(Raid, ++sequence, Time.time, null, null, "diagnostic", stage, "", 0f, feature, data: data));
        }
    }

    internal void Fault(BotComponent bot, object fault)
    {
        if (DiskEnabled && bot != null)
        {
            WriteEntry(new Entry(Raid, ++sequence, Time.time, bot.ProfileId, null, "fault", "module-fault", "", 0f, data: fault));
        }
    }

    private void WriteEntry(Entry entry)
    {
        try
        {
            EnsureWriter();
            string line;
            try
            {
                line = JsonConvert.SerializeObject(entry);
            }
            catch (JsonException ex)
            {
                if (++droppedPayloads == 1)
                {
                    Logger.LogWarning("SAIN skipped an invalid tactical journal entry: " + ex.Message);
                }
                return;
            }
            output.WriteLine(line);
            writtenKinds.TryGetValue(entry.Feature ?? entry.Kind, out int n);
            writtenKinds[entry.Feature ?? entry.Kind] = n + 1;
            if (entry.Time >= nextFlush)
            {
                output.Flush();
                nextFlush = entry.Time + 2f;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            FailWriter(ex);
        }
    }

    public void Dispose()
    {
        if (closed)
        {
            return;
        }
        closed = true;
        observers = Array.Empty<Action<Entry>>();
        counts.Clear();
        try
        {
            if (output != null && !failed)
            {
                output.WriteLine(
                    JsonConvert.SerializeObject(
                        new
                        {
                            schema = 1,
                            session = Raid,
                            stage = "summary",
                            writtenByFeatureOrKind = writtenKinds,
                            observerFailed,
                            droppedPayloads,
                        }
                    )
                );
                WriteBoundary("diagnostics-end", ++sequence);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            FailWriter(ex);
        }
        finally
        {
            try
            {
                output?.Dispose();
            }
            finally
            {
                RaidDiagnostics.JournalMaintenance.ExitRaid(writtenDirectory);
            }
        }
    }
}
