using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading;
using EFT;
using HarmonyLib;
using SAIN.Components;
using UnityEngine;

namespace PortBaseline;

// Installed only in the DEV fixture. Each call subtracts the inclusive time and
// allocations of any nested instrumented calls on the same Unity thread.
internal sealed class DevRegistryPerformance : IDisposable
{
    private static DevRegistryPerformance current;
    private readonly Dictionary<MethodBase,int> slots = new();
    private readonly List<string> names = new();
    private readonly Harmony patches = new("local.dev.registry.performance");
    private readonly StreamWriter samples, frames;
    private readonly int mainThread = Thread.CurrentThread.ManagedThreadId;
    private readonly long origin = Stopwatch.GetTimestamp();
    private long playStart;
    private int bucket = -1;
    private int depth;
    private readonly long[] nestedTime = new long[128], nestedBytes = new long[128];
    private Counts[] counts;
    private struct Counts { public long Calls, Ticks, Max, Bytes; }
    private struct Stamp { public int Slot; public long At, Bytes; public bool Measured; }

    internal DevRegistryPerformance(string folder)
    {
        samples = new StreamWriter(Path.Combine(folder,"method-costs.csv"));
        frames = new StreamWriter(Path.Combine(folder,"performance-frames.csv"));
        samples.WriteLine("phase,second,method,calls,selfTicks,maxSelfTicks,selfBytes,frequency");
        frames.WriteLine("phase,second,utcTicks,frame,deltaSeconds");
        try
        {
            foreach (var spec in new[] {
                "EnemyVisionClass.TickEnemy","EnemyVisionClass.UpdateVisibleState","SAINBotMedicalClass.ManualUpdate",
                "EnemyDecisionClass.GetDecision","CombatWeaponSelection.Update","CombatWeaponSelection.Draw",
                "RifleReloadCheck.AllowsDefaultPrimary","OpenLeafCarver.Tick","OpenLeafCarver.Discover",
                "OpenLeafCarver.Register","OpenLeafCarver.DoorChanged","OpenLeafCarver.CrossesNewCut" })
            {
                var parts=spec.Split('.');
                var type=Array.Find(typeof(BotComponent).Assembly.GetTypes(), t=>t.Name==parts[0]);
                var method=AccessTools.DeclaredMethod(type,parts[1]) ?? throw new MissingMethodException(spec);
                slots.Add(method,names.Count);
                names.Add(spec);
                var prefix=nameof(Begin);
                if(parts[0]=="SAINBotMedicalClass") { names.Add(spec+".using"); prefix=nameof(BeginMedical); }
                if(parts[0]=="RifleReloadCheck") { names.Add(spec+".otherSlot"); prefix=nameof(BeginSlot); }
                patches.Patch(method,new HarmonyMethod(typeof(DevRegistryPerformance),prefix),
                    finalizer:new HarmonyMethod(typeof(DevRegistryPerformance),nameof(End)));
            }
            counts = new Counts[names.Count];
            current = this;
        }
        catch { Dispose(); throw; }
    }

    private static void Begin(MethodBase __originalMethod, out Stamp __state) => Enter(__originalMethod,0,out __state);
    private static void BeginMedical(MethodBase __originalMethod, SAIN.SAINComponent.Classes.SAINBotMedicalClass __instance, out Stamp __state) =>
        Enter(__originalMethod,__instance.BotOwner?.Medecine?.Using == true ? 1 : 0,out __state);
    private static void BeginSlot(MethodBase __originalMethod, BotWeaponSelector __0, out Stamp __state) =>
        Enter(__originalMethod,__0.EquipmentSlot == __0._mainWeapon ? 0 : 1,out __state);

    private static void Enter(MethodBase method,int offset,out Stamp state)
    {
        state = default;
        var p = current;
        if(p == null || Thread.CurrentThread.ManagedThreadId != p.mainThread || p.depth >= p.nestedTime.Length) return;
        int slot=p.slots[method]+offset;
        int level=p.depth++;
        p.nestedTime[level]=p.nestedBytes[level]=0;
        state=new Stamp { Slot=slot, Measured=true, Bytes=GC.GetAllocatedBytesForCurrentThread(), At=Stopwatch.GetTimestamp() };
    }
    private static void End(Stamp __state)
    {
        if(!__state.Measured) return;
        long inclusive=Stopwatch.GetTimestamp()-__state.At, bytes=GC.GetAllocatedBytesForCurrentThread()-__state.Bytes;
        var p=current;
        int level=--p.depth;
        long own=inclusive-p.nestedTime[level], allocated=bytes-p.nestedBytes[level];
        ref Counts c=ref p.counts[__state.Slot];
        c.Calls++; c.Ticks+=own; c.Bytes+=allocated; if(own>c.Max)c.Max=own;
        if(level>0) { p.nestedTime[level-1]+=inclusive; p.nestedBytes[level-1]+=bytes; }
    }
    internal void Playing()
    {
        if(playStart!=0)return;
        FlushBucket(); playStart=Stopwatch.GetTimestamp(); bucket=0;
    }
    internal void Frame()
    {
        long now=Stopwatch.GetTimestamp();
        int second=(int)((now-(playStart==0?origin:playStart))/Stopwatch.Frequency);
        if(second!=bucket) { FlushBucket(); bucket=second; }
        frames.WriteLine(FormattableString.Invariant($"{(playStart==0?"load":"play")},{second},{DateTime.UtcNow.Ticks},{Time.frameCount},{Time.unscaledDeltaTime:R}"));
    }
    private void FlushBucket()
    {
        if(counts==null)return;
        for(int i=0;i<counts.Length;i++)
        {
            var c=counts[i]; if(c.Calls==0)continue;
            samples.WriteLine(FormattableString.Invariant($"{(playStart==0?"load":"play")},{bucket},{names[i]},{c.Calls},{c.Ticks},{c.Max},{c.Bytes},{Stopwatch.Frequency}"));
            counts[i]=default;
        }
        samples.Flush(); frames.Flush();
    }
    public void Dispose()
    {
        current=null;
        patches.UnpatchSelf();
        FlushBucket(); samples.Dispose(); frames.Dispose();
    }
}
