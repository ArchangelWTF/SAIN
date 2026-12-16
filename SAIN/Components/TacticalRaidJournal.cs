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

    private Action<Entry>[] _observers = Array.Empty<Action<Entry>>();

    public event Action<Entry> Observed
    {
        add
        {
            if (value == null || _closed)
            {
                return;
            }
            Array.Resize(ref _observers, _observers.Length + 1);
            _observers[_observers.Length - 1] = value;
        }
        remove
        {
            int index = Array.LastIndexOf(_observers, value);
            if (index < 0)
            {
                return;
            }
            var next = new Action<Entry>[_observers.Length - 1];
            Array.Copy(_observers, next, index);
            Array.Copy(_observers, index + 1, next, index, next.Length - index);
            _observers = next;
        }
    }

    public string Raid { get; } = Guid.NewGuid().ToString("N");
    private readonly Dictionary<(string Actor, string Action, string Phase), int> _counts = new();
    private StreamWriter _output;
    private string _writtenDirectory;
    private readonly DateTime _startedUtc = DateTime.UtcNow;
    private string _map;

    private bool DiskEnabled
    {
        get { return !_closed && !_failed && SAINPlugin.LoadedPreset?.GlobalSettings.General.WriteTacticalJournal == true; }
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

    private readonly Dictionary<(string Actor, string Feature), float> _nextSample = new();
    private readonly Dictionary<string, int> _writtenKinds = new();
    private object _writtenPreset;
    private object _writtenTactics;
    private bool _previousQuiet;
    private DiagnosticLogLevel _previousLevel;

    // Rate-limit measurements before constructing their payload. Never throttle confirmed actions.
    internal bool Sample(string actor, string feature, float interval = 5f)
    {
        if (!WritesDebug)
        {
            return false;
        }
        float now = Time.time;
        var key = (actor, feature);
        if (_nextSample.TryGetValue(key, out float next) && now < next)
        {
            return false;
        }
        _nextSample[key] = now + interval;
        return true;
    }

    internal string LocalProfile { get; private set; }

    internal void UpdateLocation(string location, string playerProfileId = null)
    {
        if (_closed)
        {
            return;
        }
        if (LocalProfile == null && !string.IsNullOrWhiteSpace(playerProfileId))
        {
            LocalProfile = playerProfileId;
        }
        bool known = !string.IsNullOrWhiteSpace(location) && !string.Equals(location, "unknown", StringComparison.OrdinalIgnoreCase);
        bool changed = known && !string.Equals(location, _map, StringComparison.Ordinal);
        if (changed)
        {
            _map = location;
        }
        if (!DiskEnabled)
        {
            return;
        }
        if (
            _output != null
            && !changed
            && ReferenceEquals(_writtenPreset, SAINPlugin.LoadedPreset)
            && ReferenceEquals(_writtenTactics, SAIN.Preset.Server.ServerConfigClient.Tactics)
            && _previousQuiet == Settings.QuietLogging
            && _previousLevel == Settings.LogLevel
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
                WriteBoundary("raid-location", ++_sequence);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            FailWriter(ex);
        }
    }

    private bool EnsureWriter()
    {
        if (_output != null)
        {
            return false;
        }
        var directory = Path.Combine(BepInEx.Paths.BepInExRootPath, "SAIN", "TacticalJournal");
        Directory.CreateDirectory(directory);
        _output = new StreamWriter(
            new FileStream(Path.Combine(directory, Raid + ".jsonl"), FileMode.CreateNew, FileAccess.Write, FileShare.Read)
        );
        _writtenDirectory = directory;
        WriteBoundary("raid-start", 0);
        WriteConfigurationIfChanged();
        return true;
    }

    private void WriteBoundary(string stage, int number)
    {
        _output.WriteLine(
            JsonConvert.SerializeObject(
                new
                {
                    schema = 1,
                    producer = "SAIN",
                    session = Raid,
                    sequence = number,
                    stage,
                    map = _map,
                    playerProfileId = LocalProfile,
                    utc = stage == "raid-start" ? _startedUtc : DateTime.UtcNow,
                    realtime = Time.realtimeSinceStartup,
                }
            )
        );
        _output.Flush();
    }

    private void WriteConfigurationIfChanged()
    {
        var preset = SAINPlugin.LoadedPreset;
        var tactics = SAIN.Preset.Server.ServerConfigClient.Tactics;
        if (
            ReferenceEquals(_writtenPreset, preset)
            && ReferenceEquals(_writtenTactics, tactics)
            && _previousQuiet == Settings.QuietLogging
            && _previousLevel == Settings.LogLevel
        )
        {
            return;
        }
        _output.WriteLine(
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
        _output.Flush();
        _writtenPreset = preset;
        _writtenTactics = tactics;
        _previousQuiet = Settings.QuietLogging;
        _previousLevel = Settings.LogLevel;
    }

    private void FailWriter(Exception ex)
    {
        _failed = true;
        Logger.LogWarning("SAIN tactical journal writer: " + ex.Message);
    }

    public TacticalRaidJournal()
    {
        RaidDiagnostics.JournalMaintenance.EnterRaid();
    }

    private bool _closed;
    private bool _failed;
    private bool _observerFailed;
    private int _sequence;
    private int _droppedPayloads;
    private float _nextFlush;

    internal bool Recording
    {
        get { return !_closed && (_observers.Length > 0 || WritesActions); }
    }

    public int Count(string actor, string action, string phase)
    {
        return _counts.TryGetValue((actor, action, phase), out int value) ? value : 0;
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
        var entry = new Entry(Raid, ++_sequence, Time.time, bot.ProfileId, target, kind, stage, detail, value, feature, action, data);
        if (kind == "decision" || kind == "maneuver")
        {
            var key = (entry.Actor, detail, stage);
            _counts.TryGetValue(key, out int n);
            _counts[key] = n + 1;
        }
        foreach (var observer in _observers)
        {
            try
            {
                observer(entry);
            }
            catch (Exception ex)
            {
                if (!_observerFailed)
                {
                    Logger.LogWarning("SAIN tactical journal observer: " + ex.Message);
                }
                _observerFailed = true;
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
        WriteEntry(new Entry(Raid, ++_sequence, Time.time, bot.ProfileId, target, "diagnostic", stage, "", 0f, feature, data: data));
    }

    internal void RaidDetail(string feature, string stage, object data)
    {
        if (WritesDebug)
        {
            WriteEntry(new Entry(Raid, ++_sequence, Time.time, null, null, "diagnostic", stage, "", 0f, feature, data: data));
        }
    }

    internal void Fault(BotComponent bot, object fault)
    {
        if (DiskEnabled && bot != null)
        {
            WriteEntry(new Entry(Raid, ++_sequence, Time.time, bot.ProfileId, null, "fault", "module-fault", "", 0f, data: fault));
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
                if (++_droppedPayloads == 1)
                {
                    Logger.LogWarning("SAIN skipped an invalid tactical journal entry: " + ex.Message);
                }
                return;
            }
            _output.WriteLine(line);
            _writtenKinds.TryGetValue(entry.Feature ?? entry.Kind, out int n);
            _writtenKinds[entry.Feature ?? entry.Kind] = n + 1;
            if (entry.Time >= _nextFlush)
            {
                _output.Flush();
                _nextFlush = entry.Time + 2f;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            FailWriter(ex);
        }
    }

    public void Dispose()
    {
        if (_closed)
        {
            return;
        }
        _closed = true;
        _observers = Array.Empty<Action<Entry>>();
        _counts.Clear();
        try
        {
            if (_output != null && !_failed)
            {
                _output.WriteLine(
                    JsonConvert.SerializeObject(
                        new
                        {
                            schema = 1,
                            session = Raid,
                            stage = "summary",
                            writtenByFeatureOrKind = _writtenKinds,
                            observerFailed = _observerFailed,
                            droppedPayloads = _droppedPayloads,
                        }
                    )
                );
                WriteBoundary("diagnostics-end", ++_sequence);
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
                _output?.Dispose();
            }
            finally
            {
                RaidDiagnostics.JournalMaintenance.ExitRaid(_writtenDirectory);
            }
        }
    }
}
