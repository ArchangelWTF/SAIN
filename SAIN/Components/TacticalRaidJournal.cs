using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace SAIN.Components;

// One writer belongs to one raid. Diagnostics do not own a bot or change its decisions.
public sealed class TacticalRaidJournal : IDisposable
{
    public readonly struct Entry(string raid,int sequence,float time,string actor,string target,
        string kind,string stage,string detail,float value,string feature=null,string action=null)
    {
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
            if (value==null || closed) return;
            Array.Resize(ref observers,observers.Length+1);
            observers[observers.Length-1]=value;
        }
        remove
        {
            int index=Array.LastIndexOf(observers,value);
            if (index<0) return;
            var next=new Action<Entry>[observers.Length-1];
            Array.Copy(observers,next,index);
            Array.Copy(observers,index+1,next,index,next.Length-index);
            observers=next;
        }
    }
    public string Raid { get; } = Guid.NewGuid().ToString("N");
    private readonly Dictionary<(string Actor,string Action,string Phase),int> counts = new();
    private StreamWriter output;
    private string writtenDirectory;
    private readonly DateTime startedUtc = DateTime.UtcNow;
    private string map;
    private bool DiskEnabled => !closed && !failed && SAINPlugin.LoadedPreset?.GlobalSettings.General.WriteTacticalJournal == true;

    internal Review.ReviewSession Review { get; private set; }

    internal void EnableReplay(bool essential, bool extended)
    {
        if (!closed && Review == null) Review = new Review.ReviewSession(Raid, essential, extended, () => ++sequence);
    }

    internal void UpdateLocation(string location)
    {
        if (closed) return;
        bool known = !string.IsNullOrWhiteSpace(location) && !string.Equals(location, "unknown", StringComparison.OrdinalIgnoreCase);
        bool changed = known && !string.Equals(location, map, StringComparison.Ordinal);
        if (changed) map = location;
        int? mapSequence = changed && (output != null || Review?.Recording == true) ? ++sequence : (int?)null;
        Review?.UpdateLocation(map, mapSequence);
        if (!DiskEnabled || output != null && !changed) return;
        try
        {
            bool opened = EnsureWriter();
            if (changed && !opened)
                WriteBoundary("raid-location", mapSequence ?? ++sequence);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { FailWriter(ex); }
    }

    private bool EnsureWriter()
    {
        if (output != null) return false;
        var directory = Path.Combine(BepInEx.Paths.BepInExRootPath, "SAIN", "TacticalJournal");
        Directory.CreateDirectory(directory);
        output = new StreamWriter(new FileStream(Path.Combine(directory, Raid + ".jsonl"),
            FileMode.CreateNew, FileAccess.Write, FileShare.Read));
        writtenDirectory = directory;
        WriteBoundary("raid-start", 0);
        return true;
    }

    private void WriteBoundary(string stage, int number)
    {
        output.WriteLine(JsonConvert.SerializeObject(new { schema = 1, producer = "SAIN", session = Raid,
            sequence = number, stage, map, utc = stage == "raid-start" ? startedUtc : DateTime.UtcNow,
            realtime = Time.realtimeSinceStartup }));
        output.Flush();
    }

    private void FailWriter(Exception ex)
    {
        failed = true;
        Logger.LogWarning("SAIN tactical journal writer: " + ex.Message);
    }

    public TacticalRaidJournal() => RaidDiagnostics.JournalMaintenance.EnterRaid();
    private bool closed, failed, observerFailed;
    private int sequence;
    private float nextFlush;

    internal bool Recording => !closed && (observers.Length>0 || Review?.Recording == true ||
        !failed && SAINPlugin.LoadedPreset?.GlobalSettings.General.WriteTacticalJournal == true);

    public int Count(string actor,string action,string phase) =>
        counts.TryGetValue((actor,action,phase),out int value) ? value : 0;

    internal void Record(BotComponent bot,string kind,string stage,string detail="",float value=0f,string target=null,string feature=null,string action=null)
    {
        if (!Recording || bot == null) return;
        // A victim's current opponent is not evidence of who killed them.
        if (target == null && (kind != "combat" || stage != "death"))
            target = bot.GoalEnemy?.EnemyProfileId;
        if (Review?.Recording == true) Review.Start();
        var entry = new Entry(Raid,++sequence,Time.time,bot.ProfileId,target,
            kind,stage,detail,value,feature,action);
        if (kind == "decision" || kind == "maneuver")
        {
            var key = (entry.Actor,detail,stage);
            counts.TryGetValue(key,out int n);
            counts[key] = n+1;
        }
        if (Review?.Recording == true)
            Review.Record(entry,feature,action,bot.Player?.Profile?.Nickname);
        foreach (var observer in observers)
        {
            try { observer(entry); }
            catch (Exception ex)
            {
                if (!observerFailed) Logger.LogWarning("SAIN tactical journal observer: " + ex.Message);
                observerFailed = true;
            }
        }
        if (failed || SAINPlugin.LoadedPreset?.GlobalSettings.General.WriteTacticalJournal != true) return;
        try
        {
            EnsureWriter();
            output.WriteLine(JsonConvert.SerializeObject(entry));
            if (entry.Time >= nextFlush) { output.Flush(); nextFlush = entry.Time+2f; }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            FailWriter(ex);
        }
    }

    public void Dispose()
    {
        if (closed) return;
        closed = true;
        Review?.Close();
        Review = null;
        observers=Array.Empty<Action<Entry>>();
        counts.Clear();
        try
        {
            if (output != null && !failed) WriteBoundary("diagnostics-end", ++sequence);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { FailWriter(ex); }
        finally
        {
            try { output?.Dispose(); }
            finally { RaidDiagnostics.JournalMaintenance.ExitRaid(writtenDirectory); }
        }
    }
}
