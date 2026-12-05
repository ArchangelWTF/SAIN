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
        string kind,string stage,string detail,float value)
    {
        public string Raid { get; } = raid;
        public int Sequence { get; } = sequence;
        public float Time { get; } = time;
        public string Actor { get; } = actor;
        public string Target { get; } = target;
        public string Kind { get; } = kind;
        public string Stage { get; } = stage;
        public string Detail { get; } = detail;
        public float Value { get; } = value;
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
    private bool closed, failed, observerFailed;
    private int sequence;
    private float nextFlush;

    internal bool Recording => !closed && (observers.Length>0 ||
        !failed && SAINPlugin.LoadedPreset?.GlobalSettings.General.WriteTacticalJournal == true);

    public int Count(string actor,string action,string phase) =>
        counts.TryGetValue((actor,action,phase),out int value) ? value : 0;

    internal void Record(BotComponent bot,string kind,string stage,string detail="",float value=0f,string target=null)
    {
        if (!Recording || bot == null) return;
        // A victim's current opponent is not evidence of who killed them.
        if (target == null && (kind != "combat" || stage != "death"))
            target = bot.GoalEnemy?.EnemyProfileId;
        var entry = new Entry(Raid,++sequence,Time.time,bot.ProfileId,target,
            kind,stage,detail,value);
        if (kind == "decision" || kind == "maneuver")
        {
            var key = (entry.Actor,detail,stage);
            counts.TryGetValue(key,out int n);
            counts[key] = n+1;
        }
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
            if (output == null)
            {
                var dir = Path.Combine(BepInEx.Paths.BepInExRootPath,"SAIN","TacticalJournal");
                Directory.CreateDirectory(dir);
                output = new StreamWriter(new FileStream(Path.Combine(dir,Raid+".jsonl"),
                    FileMode.CreateNew,FileAccess.Write,FileShare.Read));
            }
            output.WriteLine(JsonConvert.SerializeObject(entry));
            if (entry.Time >= nextFlush) { output.Flush(); nextFlush = entry.Time+2f; }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            failed = true;
            Logger.LogWarning("SAIN tactical journal writer: " + ex.Message);
        }
    }

    public void Dispose()
    {
        closed = true;
        observers=Array.Empty<Action<Entry>>();
        counts.Clear();
        output?.Dispose();
    }
}
