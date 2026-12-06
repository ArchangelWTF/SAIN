using System;
using System.Collections.Generic;
using System.Diagnostics;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SAIN.Interop;
using UnityEngine;

namespace SAIN.Components.Review;

internal sealed class ReviewSession
{
    private static readonly JsonSerializerSettings reportJson = new() {
        ContractResolver = new Newtonsoft.Json.Serialization.DefaultContractResolver {
            NamingStrategy = new Newtonsoft.Json.Serialization.CamelCaseNamingStrategy()
        }
    };
    internal string Raid { get; }
    private readonly Queue<JObject> pending = new();
    private const int Capacity = 2048;
    private readonly bool essential, extended;
    private readonly Dictionary<string, ShotWindow> shots = new();
    private struct ShotWindow { public float NextDetail, Until; public int Count; }
    private CombatReport report;
    private TacticCounters counters;
    private readonly Func<int> nextSequence;
    private readonly Func<long> timestamp;
    private long dropped;
    private bool closed, flushing, started;
    private string map;

    internal ReviewSession(string raid, bool essential, bool extended, Func<int> nextSequence, Func<long> timestamp = null)
    {
        Raid = raid;
        this.nextSequence = nextSequence;
        this.timestamp = timestamp ?? Stopwatch.GetTimestamp;
        this.essential = essential || extended;
        this.extended = extended;
        TacticalDecisions.Attach(this);
    }

    internal bool Recording => !closed && essential && TacticalDecisions.HasReader;
    internal bool Extended => Recording && extended;
    private JObject Event(string feature, string stage, string actor="", string target="", string decision="", string reason="", int? number=null) =>
        new() { ["producer"]="SAIN", ["schema"]=1, ["session"]=Raid, ["realtime"]=Time.realtimeSinceStartup,
            ["sequence"]=number ?? nextSequence(), ["profileId"]=actor, ["botInstance"]=actor, ["name"]=actor,
            ["feature"]=feature, ["stage"]=stage, ["decision"]=decision, ["reason"]=reason, ["target"]=target, ["map"]=map };

    internal void UpdateLocation(string location,int? number=null)
    {
        bool changed = !string.IsNullOrWhiteSpace(location) && location != "unknown" && map != location;
        if (changed) map = location;
        if (!Recording) return;
        if (!started) Start();
        else if (changed) Enqueue(Event("C13","raid-location",number:number));
    }

    internal void Start()
    {
        if (started) return;
        started = true;
        Enqueue(Event("C13","raid-start",number:0));
        if (!extended) return;
        report = new CombatReport(Raid);
        counters = new TacticCounters(Raid);
        foreach (var feature in new[] {"T01","T02","T04"})
        {
            var config=Event(feature,"configuration");
            config["enabled"]=true; config["combatEnabled"]=true; config["weaponEnabled"]=true;
            Enqueue(config);
        }
    }

    internal void Record(TacticalRaidJournal.Entry e, string featureId, string action, string nickname)
    {
        if (!Recording) return;
        bool detailed = e.Kind is "combat" or "weapon" or "control";
        if (e.Kind == "combat" && e.Stage == "shot") return; // CountShot emits sampled detail and complete windows.
        if (detailed && !extended || e.Kind=="decision" && e.Stage=="considered" && !extended) return;
        Start();
        string feature = e.Kind switch {
            "combat"=>"T01", "control"=>"T04", "weapon"=>"T03", "squad-throw"=>"S10",
            "siege"=>"S11", "squad-approach"=>"S03", "maneuver"=>e.Detail, _=>featureId
        };
        if (string.IsNullOrEmpty(feature)) return;
        var item=Event(feature,e.Stage,e.Actor,e.Target,action ?? e.Detail,e.Detail,e.Sequence);
        item["name"]=nickname ?? e.Actor;
        item["nativeKind"]=e.Kind;
        item["value"]=e.Value;
        if (e.Kind=="weapon")
            item["weaponJournal"]=new JObject { ["change"]=new JObject { ["state"]=e.Stage=="in hands"?"in-hands":e.Stage, ["item"]=e.Detail }};
        else if (e.Kind=="control")
            item["controlJournal"]=new JObject { ["kind"]="context", ["owner"]=e.Stage, ["previous"]=e.Detail, ["elapsed"]=e.Value };
        else if (e.Kind=="combat")
            item["combatJournal"]=new JObject { ["kind"]=e.Stage=="hit"?"hit-taken":e.Stage, ["damage"]=e.Value,
                ["context"]=new JObject { ["target"]=e.Target, ["action"]=action, ["feature"]=featureId } };
        Enqueue(item);
    }

    internal bool CountShot(string actor)
    {
        if (!Extended || actor == null) return false;
        Start();
        float now=Time.realtimeSinceStartup;
        if (!shots.TryGetValue(actor,out var window)) window.Until=now+5f;
        else if (now>=window.Until) { ShotSummary(actor, window.Count); window.Count=0; window.Until=now+5f; }
        window.Count++;
        bool sample=now>=window.NextDetail;
        if (sample) window.NextDetail=now+1;
        shots[actor]=window;
        return sample;
    }

    private void ShotSummary(string actor,int count)
    {
        var item=Event("T01","shot-summary",actor);
        item["combatJournal"]=new JObject { ["kind"]="shot-summary", ["totalShots"]=count };
        Enqueue(item);
    }

    internal void Shot(string actor, string name, string target, string source, bool? visible, bool? eyes,
        bool? muzzle, string manual, bool? light, float? age, bool? ads, string action)
    {
        var item=Event("T01","shot-detail",actor,target,action,manual);
        item["name"]=name;
        item["combatJournal"]=new JObject { ["kind"]="shot", ["totalShots"]=1, ["context"]=new JObject { ["action"]=action, ["target"]=target } };
        item["shot"]=new JObject { ["targetSource"]=source, ["visible"]=visible, ["eyeLine"]=eyes,
            ["canShoot"]=muzzle, ["manualReason"]=manual, ["whiteLight"]=light, ["contactAge"]=age, ["ads"]=ads };
        Enqueue(item);
    }

    private void Enqueue(JObject value)
    {
        if (pending.Count>=Capacity) { dropped++; return; }
        pending.Enqueue(value);
    }

    internal void Tick() => Drain(64, Stopwatch.Frequency/1000);
    internal void Flush() => Drain(int.MaxValue, long.MaxValue);
    private void Drain(int count,long budget)
    {
        if (flushing || pending.Count==0) return;
        flushing=true;
        try
        {
            var since=timestamp();
            while(count-- > 0 && pending.Count>0)
            {
                var value=pending.Dequeue();
                // Reports only consume their own channels and the terminal marker.
                var feature=(string)value["feature"];
                if (feature is "T01" or "T03" or "T04" or "C13")
                    report?.Observe(value);
                if (feature is not ("T01" or "T03" or "T04")) counters?.Observe(value);
                if (TacticalDecisions.HasEventReader)
                    TacticalDecisions.Send(value.ToString(Formatting.None), false);
                if (timestamp()-since>=budget) break;
            }
        }
        finally { flushing=false; }
    }

    internal void Close()
    {
        if (closed) return;
        closed=true;
        try
        {
            if (!started) return;
            Flush();
            foreach(var pair in shots) ShotSummary(pair.Key,pair.Value.Count);
            Flush();
            Enqueue(Event("C13","cleanup",reason:"raid-ended"));
            Flush();
            if (report != null && TacticalDecisions.HasSummaryReader)
            {
                foreach(var part in report.Finish(dropped)) TacticalDecisions.Send(JsonConvert.SerializeObject(part, reportJson),true);
                foreach(var part in counters.Finish(dropped)) TacticalDecisions.Send(JsonConvert.SerializeObject(part, reportJson),true);
            }
        }
        finally { pending.Clear(); shots.Clear(); report=null; counters=null; TacticalDecisions.Detach(this); }
    }
}
