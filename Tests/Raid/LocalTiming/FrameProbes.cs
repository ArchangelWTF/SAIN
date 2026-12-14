using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using UnityEngine;

namespace LocalTiming;

// Keep timers on the main thread. A frame's total is the union of the timed intervals.
// The component breakdown charges a child only once, also when a callback is re-entrant.
internal sealed class FrameProbes : IDisposable
{
    private static FrameProbes instance;
    private readonly Harmony hooks=new("local.sain.raidtiming.frames");
    private readonly int main=Thread.CurrentThread.ManagedThreadId;
    private StreamWriter frames, methods;
    internal Exception Failure { get; private set; }
    private readonly Dictionary<MethodBase,int> slots=new();
    private readonly List<string> names=new();
    private readonly long[] children=new long[256];
    private long[] ticks, calls;
    private long total;
    private float realtime, origin;
    private int frame=-1, second, depth;
    private struct Stamp { public int Slot; public long At; }

    internal void Start(Assembly assembly, string folder)
    {
        frames=new StreamWriter(Path.Combine(folder,"sain-frames.csv"));
        methods=new StreamWriter(Path.Combine(folder,"sain-methods.csv"));
        frames.WriteLine("frame,realtime,frameMs,sainMainMs");
        methods.WriteLine("second,method,calls,selfMs");
        var unity=new HashSet<string>{"Update","LateUpdate","FixedUpdate","OnGUI","Awake","OnEnable","Start","OnDestroy"};
        var brains=new HashSet<string>{"Update","Start","Stop","IsActive","GetNextAction","IsCurrentActionEnding","OnSteeringTicked","IsCurrentLayerEnding"};
        var internalTypes=new HashSet<string>{"GameWorldComponent","BotManagerComponent","BotComponent","PlayerComponent","EnemyController","EnemyVisionClass","EnemyDecisionClass","CoverFinderComponent","DecisionManager","SAINBotMedicalClass","BotJobsManager","DoorHandler","JobManager","TacticalRaidJournal"};
        var breakdown=new HashSet<string>{"ManualUpdate","WorldTick","Update","Tick","TickEnemy","GetDecision","ScheduleJobs","CompleteJobs","TickExposure","TickSoundCaches","TickClassGroup","SampleTacticalParticipation","Sample","SyncReplay","SyncJournalObservers"};
        var selected=new HashSet<MethodInfo>();
        foreach(var original in Harmony.GetAllPatchedMethods().ToArray())
        {
            var info=Harmony.GetPatchInfo(original);
            if (info == null) continue;
            foreach(var patch in info.Prefixes.Concat(info.Postfixes).Concat(info.Finalizers))
                if(patch.PatchMethod?.DeclaringType?.Assembly==assembly) selected.Add(patch.PatchMethod);
        }
        foreach(var type in assembly.GetTypes())
        {
            if(type.ContainsGenericParameters) continue;
            bool behaviour=typeof(MonoBehaviour).IsAssignableFrom(type), layer=type.Namespace?.StartsWith("SAIN.Layers")==true;
            bool routine=typeof(IEnumerator).IsAssignableFrom(type) || typeof(System.Runtime.CompilerServices.IAsyncStateMachine).IsAssignableFrom(type);
            foreach(var m in type.GetMethods(BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly))
                if((behaviour && unity.Contains(m.Name)) || (layer && brains.Contains(m.Name)) || (routine && m.Name=="MoveNext") ||
                    (m.Name=="ManualUpdate" && m.IsVirtual && !m.IsAbstract) || (type.Name=="ReplayObserver" && m.Name=="Sample") ||
                    (internalTypes.Contains(type.Name) && breakdown.Contains(m.Name))) selected.Add(m);
        }
        using var manifest=new StreamWriter(Path.Combine(folder,"sain-probes.txt"));
        foreach(var m in selected.OrderBy(x=>x.MetadataToken))
        {
            if(m.IsAbstract || m.ContainsGenericParameters || m.GetMethodBody()==null)continue;
            string name=m.DeclaringType.FullName+"."+m.Name;
            try
            {
                hooks.Patch(m,new HarmonyMethod(typeof(FrameProbes),nameof(Enter)),finalizer:new HarmonyMethod(typeof(FrameProbes),nameof(Leave)));
                slots.Add(m,names.Count); names.Add(name.Replace(',', '_')); manifest.WriteLine(name);
            }
            catch(Exception e){manifest.WriteLine("SKIP "+name+" "+e.GetBaseException().Message);}
        }
        ticks=new long[names.Count]; calls=new long[names.Count];
        if (names.Count == 0) throw new InvalidOperationException("No SAIN probes enabled");
        origin=Time.realtimeSinceStartup;
        instance=this;
    }

    private static void Enter(MethodBase __originalMethod,out Stamp __state)
    {
        __state=default; var s=instance;
        if(s==null || Thread.CurrentThread.ManagedThreadId!=s.main || s.depth>=s.children.Length ||
            !s.slots.TryGetValue(__originalMethod,out __state.Slot)) return;
        if(s.depth==0) s.Frame();
        s.children[s.depth++]=0;
        __state.At=Stopwatch.GetTimestamp();
    }
    private static void Leave(Stamp __state)
    {
        if(__state.At==0) return;
        long inclusive=Stopwatch.GetTimestamp()-__state.At;
        var s=instance; if(s==null)return;
        int d=--s.depth;
        s.ticks[__state.Slot]+=inclusive-s.children[d]; s.calls[__state.Slot]++;
        if(d>0)s.children[d-1]+=inclusive; else s.total+=inclusive;
    }
    // The first probe can run inside FixedUpdate. Only sample the rendered
    // delta from LateUpdate, even if several physics ticks ran in this frame.
    private int pendingFrame = -1;
    private float pendingRealtime;
    private long pendingTotal;

    private void WritePrevious(bool rendered)
    {
        if (pendingFrame < 0) return;
        string elapsed = rendered && pendingFrame + 1 == frame
            ? (Time.unscaledDeltaTime * 1000d).ToString("F4", System.Globalization.CultureInfo.InvariantCulture)
            : "";
        frames.WriteLine(FormattableString.Invariant($"{pendingFrame},{pendingRealtime:F5},{elapsed},{Ms(pendingTotal):F4}"));
        pendingFrame = -1;
    }

    internal void RenderedFrame()
    {
        Frame();
        if (Failure != null) return;
        try { WritePrevious(true); }
        catch (Exception e) { Failure = e; }
    }

    private void Frame()
    {
        int f=Time.frameCount;
        if(f==frame || Failure!=null) return;
        try
        {
            float now=Time.realtimeSinceStartup;
            if(frame>=0)
            {
                WritePrevious(false);
                pendingFrame = frame;
                pendingRealtime = realtime;
                pendingTotal = total;
                int bucket=(int)(now-origin);
                if(bucket!=second) { FlushMethods(); second=bucket; frames.Flush(); }
            }
            frame=f;
            realtime=now;
            total=0;
        }
        catch (Exception e) { Failure=e; }
    }

    private static double Ms(long t)=>1000d*t/Stopwatch.Frequency;
    private void FlushMethods()
    {
        for(int i=0;i<names.Count;i++)
        {
            if(calls[i]==0)continue;
            methods.WriteLine(FormattableString.Invariant($"{second},{names[i]},{calls[i]},{Ms(ticks[i]):F5}"));
            calls[i]=ticks[i]=0;
        }
        methods.Flush();
    }
    public void Dispose()
    {
        if(instance==this)instance=null;
        try
        {
            // The final frame has no following delta. Keep its sample for the CPU distribution.
            if(frame>=0 && Failure==null)
            {
                WritePrevious(false);
                frames.WriteLine(FormattableString.Invariant($"{frame},{realtime:F5},,{Ms(total):F4}"));
                FlushMethods();
            }
        }
        finally
        {
            try { hooks.UnpatchSelf(); }
            finally
            {
                try { frames?.Dispose(); }
                finally { methods?.Dispose(); }
            }
        }
    }
}
