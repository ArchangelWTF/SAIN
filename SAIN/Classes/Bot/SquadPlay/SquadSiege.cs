using System.Collections.Generic;
using EFT;
using SAIN.BotController.Classes;
using SAIN.Components;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.Models.Preset.Personalities;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.SquadPlay;

internal sealed class SquadSiege
{
    private readonly Dictionary<BotComponent,(SiegeExit Exit,Vector3 Position)> watches = new();
    private readonly HashSet<BotComponent> executing = new();
    private readonly List<BotComponent> eligible = new();
    private SiegeBuilding building;
    private string target, lastRefusal, lastContact;
    private float usedAt = float.NegativeInfinity, deadline, nextCheck, nextProbe, nextReport;

    internal bool TryHold(BotComponent bot)
    {
        var squad = bot.Squad.SquadInfo;
        var doors = GameWorldComponent.Instance?.Doors;
        if (doors == null || !SAINPlugin.LoadedPreset.GlobalSettings.General.WatchBuildingExits)
        { End("disabled"); return false; }
        if (building != null)
        {
            if (Time.time >= deadline) End("watch-expired");
            else if (Time.time >= nextCheck)
            {
                nextCheck=Time.time+.5f;
                if (!Sighting(squad,target,out var point,out _) ||
                    !ReferenceEquals(building,doors.TacticalRooms.Find(point+Vector3.up,doors.ResolveController(),out _,out _)))
                    End("contact-lost");
                else
                    foreach (var entry in watches)
                        if (!Available(entry.Key,squad,target) || (entry.Key.Position-entry.Value.Position).sqrMagnitude>1 ||
                            !entry.Value.Exit.IsResolved(doors.TacticalRooms.Doors,doors.TacticalRooms.Complete) ||
                            !entry.Value.Exit.VisibleFrom(entry.Key.Transform.EyePosition,35))
                        { End("coverage-lost"); break; }
            }
            return watches.ContainsKey(bot);
        }
        var id = bot.GoalEnemy?.EnemyProfileId;
        if (id == null || Time.time<nextProbe || !Available(bot,squad,id)) return false;
        nextProbe=Time.time+1;
        if (!Sighting(squad,id,out var known,out var stamp) || (id==lastContact && stamp<=usedAt+.05f)) return false;
        var map=doors.TacticalRooms.Find(known+Vector3.up,doors.ResolveController(),out var reason,out var doorId);
        if (map == null) return Refused(bot,id,reason,doorId);
        eligible.Clear();
        foreach (var member in squad.Members.Values)
            if (Available(member,squad,id)) eligible.Add(member);
        if (eligible.Count<map.Exits.Count) return Refused(bot,id,"too-few-watchers",null);
        var visible = new bool[map.Exits.Count,eligible.Count];
        for (int i=0;i<map.Exits.Count;i++)
            for (int j=0;j<eligible.Count;j++)
                visible[i,j]=map.Exits[i].VisibleFrom(eligible[j].Transform.EyePosition,35);
        var assigned=SiegeCoverage.Assign(visible);
        if (assigned == null) return Refused(bot,id,"incomplete-exit-coverage",null);
        building=map; target=lastContact=id; usedAt=stamp; nextCheck=Time.time+.5f;
        float patience=squad.LeaderComponent?.Info.Personality switch
        { EPersonality.Chad or EPersonality.GigaChad or EPersonality.Wreckless => 0, EPersonality.Normal => .4f, _ => 1 };
        deadline=Time.time+10+20*patience;
        for (int i=0;i<assigned.Length;i++)
        {
            var member=eligible[assigned[i]];
            watches[member]=(map.Exits[i],member.Position);
            Log(member,"assigned",id,map.Exits[i].Id);
        }
        return watches.ContainsKey(bot);
    }

    private static bool Available(BotComponent bot,Squad squad,string id)
    {
        if (bot==null || !bot.BotActive || bot.IsDead || !bot.SAINLayersActive || bot.Squad?.SquadInfo!=squad ||
            bot.GoalEnemy?.EnemyProfileId!=id || !bot.GoalEnemy.EnemyKnown || bot.Player.Environment==EnvironmentType.Indoor ||
            bot.Memory.Location.IsIndoors || bot.BotOwner.Memory.IsUnderFire || bot.DoorTactic.Active ||
            bot.Decision.CurrentSelfDecision!=ESelfActionType.None || bot.Grenade.GrenadeDangerPoint!=null ||
            !TacticalRoleScope.Supports(bot) || !TacticalIntegration.Allows(bot)) return false;
        foreach (var e in bot.EnemyController.KnownEnemies) if (e?.IsVisible==true) return false;
        return true;
    }

    private static bool Sighting(Squad squad,string id,out Vector3 point,out float at)
    {
        at=float.NegativeInfinity; point=default;
        foreach (var member in squad.Members.Values)
        {
            var e=member?.GoalEnemy;
            if (member==null || !member.BotActive || member.IsDead || e?.EnemyProfileId!=id || !e.EnemyKnown) continue;
            if (e.IsVisible) { point=e.EnemyPosition; at=Time.time; return true; }
            var seen=e.KnownPlaces.LastSeenPlace;
            var shared=e.KnownPlaces.LastSquadSeenPlace;
            if (shared!=null && (seen==null || shared.TimeSincePositionUpdated<seen.TimeSincePositionUpdated)) seen=shared;
            if (seen==null || seen.TimeSincePositionUpdated is <0 or >15) continue;
            float t=Time.time-seen.TimeSincePositionUpdated;
            if (t>at) { at=t; point=seen.Position; }
        }
        return float.IsFinite(at);
    }

    internal bool Watch(BotComponent bot,out Vector3 center)
    {
        center=default;
        if (!watches.TryGetValue(bot,out var watch)) return false;
        center=watch.Exit.Center;
        if (executing.Add(bot)) Log(bot,"watching",target,watch.Exit.Id);
        return true;
    }

    internal string Display(BotComponent bot) => executing.Contains(bot) && bot.BotActivation.CurrentAction is Layers.Combat.Squad.SiegeWatchAction
        ? "SAIN:Action:Squad siege:Watching exit" : null;
    internal void Stopped(BotComponent bot) { if (executing.Contains(bot)) End("watch-interrupted"); }
    private void End(string reason)
    {
        if (building == null) return;
        // A sighting received during this watch cannot justify immediately restarting it.
        usedAt = Time.time;
        nextProbe = Time.time + 1f;
        foreach (var member in watches) Log(member.Key,reason,target,member.Value.Exit.Id);
        watches.Clear(); executing.Clear(); building=null;
    }
    private bool Refused(BotComponent bot,string id,string reason,string door)
    {
        if (reason!=lastRefusal || Time.time>=nextReport)
        { Log(bot,reason,id,door); lastRefusal=reason; nextReport=Time.time+10; }
        return false;
    }
    private static void Log(BotComponent bot,string stage,string contact,string exit) =>
        GameWorldComponent.Instance?.TacticalJournal.Record(bot,"siege",stage,target:contact,detail:exit);
}
