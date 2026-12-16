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
    private readonly Dictionary<BotComponent, (SiegeExit Exit, Vector3 Position)> watches = new();
    private readonly HashSet<BotComponent> executing = new();
    private readonly List<BotComponent> eligible = new();
    private readonly Dictionary<BotComponent, float> restarting = new();
    private SiegeBuilding building;
    private SiegeBuilding rolledBuilding;
    private readonly Dictionary<string, bool> gaps = new();
    private string rolledTarget;
    private float lastSighting = float.NegativeInfinity;
    private readonly System.Random random = new();
    internal System.Func<double> GapRoll { get; set; }

    private bool AllowGap(int index)
    {
        string exit = rolledBuilding.Exits[index].Id;
        if (!gaps.TryGetValue(exit, out bool allowed))
        {
            gaps[exit] = allowed = (GapRoll?.Invoke() ?? random.NextDouble()) < .35;
        }
        return allowed;
    }

    private string target;
    private string lastRefusal;
    private string lastContact;
    private float usedAt = float.NegativeInfinity;
    private float deadline;
    private float nextCheck;
    private float nextProbe;
    private float nextReport;

    // Retain only the assigned contact during actual surveillance. Never refresh its evidence
    // or extend ordinary enemy memory once the watch ends.
    internal bool RetainsContact(BotComponent bot, string id, float now)
    {
        if (building == null || target != id || bot.GoalEnemy?.EnemyProfileId != id || !watches.ContainsKey(bot))
        {
            return false;
        }
        if (now >= deadline)
        {
            End("watch-expired");
            return false;
        }
        return executing.Contains(bot) || restarting.TryGetValue(bot, out var until) && now < until;
    }

    private static float WatchDuration(EPersonality? leader)
    {
        return leader switch
        {
            EPersonality.Chad or EPersonality.GigaChad or EPersonality.Wreckless => 60f,
            EPersonality.Rat or EPersonality.Coward or EPersonality.Timmy or EPersonality.SnappingTurtle => 300f,
            _ => 180f,
        };
    }

    internal bool TryHold(BotComponent bot)
    {
        var squad = bot.Squad.SquadInfo;
        var doors = GameWorldComponent.Instance?.Doors;
        if (doors == null || !SAINPlugin.LoadedPreset.GlobalSettings.General.WatchBuildingExits)
        {
            End("disabled");
            return false;
        }
        if (building != null)
        {
            if (Time.time >= deadline)
            {
                End("watch-expired");
            }
            else if (RestartTimedOut())
            {
                End("watch-interrupted");
            }
            else if (Time.time >= nextCheck)
            {
                nextCheck = Time.time + .5f;
                if (
                    !Sighting(squad, target, out var point, out _, continuing: true)
                    || !ReferenceEquals(building, doors.TacticalRooms.Find(point + Vector3.up, doors.ResolveController(), out _, out _))
                )
                {
                    End("contact-lost");
                }
                else
                {
                    foreach (var entry in watches)
                    {
                        if (
                            !Available(entry.Key, squad, target)
                            || (entry.Key.Position - entry.Value.Position).sqrMagnitude > 1
                            || !entry.Value.Exit.IsResolved(doors.TacticalRooms.Doors, doors.TacticalRooms.Complete)
                            || !entry.Value.Exit.VisibleFrom(entry.Key.Transform.EyePosition, 35)
                        )
                        {
                            End("coverage-lost");
                            break;
                        }
                    }
                }
            }
            return watches.ContainsKey(bot);
        }
        var id = bot.GoalEnemy?.EnemyProfileId;
        if (id == null || Time.time < nextProbe || !Available(bot, squad, id))
        {
            return false;
        }
        nextProbe = Time.time + 1;
        if (!Sighting(squad, id, out var known, out var stamp) || (id == lastContact && stamp <= usedAt + .05f))
        {
            return false;
        }
        var map = doors.TacticalRooms.Find(known + Vector3.up, doors.ResolveController(), out var reason, out var doorId);
        if (map == null)
        {
            return Refused(bot, id, reason, doorId);
        }
        eligible.Clear();
        foreach (var member in squad.Members.Values)
        {
            if (Available(member, squad, id))
            {
                eligible.Add(member);
            }
        }
        if (rolledBuilding != map || rolledTarget != id || stamp - lastSighting > 15f)
        {
            gaps.Clear();
            rolledTarget = id;
            rolledBuilding = map;
        }
        lastSighting = stamp;
        if (eligible.Count < 2)
        {
            return Refused(bot, id, "too-few-watchers", null);
        }
        var visible = new bool[map.Exits.Count, eligible.Count];
        for (int i = 0; i < map.Exits.Count; i++)
        {
            for (int j = 0; j < eligible.Count; j++)
            {
                visible[i, j] = map.Exits[i].VisibleFrom(eligible[j].Transform.EyePosition, 35);
            }
        }
        var assigned = SiegeCoverage.Assign(visible, AllowGap);
        if (assigned == null)
        {
            return Refused(bot, id, "incomplete-exit-coverage", null);
        }
        building = map;
        target = lastContact = id;
        usedAt = stamp;
        nextCheck = Time.time + .5f;
        deadline = Time.time + WatchDuration(squad.LeaderComponent?.Info.Personality);
        for (int i = 0; i < assigned.Length; i++)
        {
            if (assigned[i] < 0)
            {
                Log(bot, "unwatched-exit", id, map.Exits[i].Id);
                continue;
            }
            var member = eligible[assigned[i]];
            watches[member] = (map.Exits[i], member.Position);
            Log(member, "assigned", id, map.Exits[i].Id);
        }
        return watches.ContainsKey(bot);
    }

    private static bool Available(BotComponent bot, Squad squad, string id)
    {
        if (
            bot == null
            || !bot.BotActive
            || bot.IsDead
            || !bot.SAINLayersActive
            || bot.Squad?.SquadInfo != squad
            || bot.GoalEnemy?.EnemyProfileId != id
            || !bot.GoalEnemy.EnemyKnown
            || bot.Player.Environment == EnvironmentType.Indoor
            || bot.Memory.Location.IsIndoors
            || bot.BotOwner.Memory.IsUnderFire
            || bot.DoorTactic.Active
            || bot.Decision.CurrentSelfDecision != ESelfActionType.None
            || bot.Grenade.GrenadeDangerPoint != null
            || !TacticalRoleScope.Supports(bot)
            || !TacticalIntegration.Allows(bot)
        )
        {
            return false;
        }
        foreach (var e in bot.EnemyController.KnownEnemies)
        {
            if (e?.IsVisible == true)
            {
                return false;
            }
        }
        return true;
    }

    private static bool Sighting(Squad squad, string id, out Vector3 point, out float at, bool continuing = false)
    {
        at = float.NegativeInfinity;
        point = default;
        foreach (var member in squad.Members.Values)
        {
            var e = member?.GoalEnemy;
            if (member == null || !member.BotActive || member.IsDead || e?.EnemyProfileId != id || !e.EnemyKnown)
            {
                continue;
            }
            if (e.IsVisible)
            {
                point = e.EnemyPosition;
                at = Time.time;
                return true;
            }
            var seen = e.KnownPlaces.LastSeenPlace;
            var shared = e.KnownPlaces.LastSquadSeenPlace;
            if (shared != null && (seen == null || shared.TimeSincePositionUpdated < seen.TimeSincePositionUpdated))
            {
                seen = shared;
            }
            // A recent observation is required to start a watch. Once posted, losing sight
            // inside the same building is expected. A newer sighting elsewhere still cancels it.
            if (seen == null || seen.TimeSincePositionUpdated < 0 || !continuing && seen.TimeSincePositionUpdated > 15f)
            {
                continue;
            }
            float t = Time.time - seen.TimeSincePositionUpdated;
            if (t > at)
            {
                at = t;
                point = seen.Position;
            }
        }
        return float.IsFinite(at);
    }

    internal bool Watch(BotComponent bot, out Vector3 center)
    {
        center = default;
        if (!watches.TryGetValue(bot, out var watch))
        {
            return false;
        }
        center = watch.Exit.Center;
        restarting.Remove(bot);
        if (executing.Add(bot))
        {
            Log(bot, "watching", target, watch.Exit.Id);
        }
        return true;
    }

    internal string Display(BotComponent bot)
    {
        return executing.Contains(bot) && bot.BotActivation.CurrentAction is Layers.Combat.Squad.SiegeWatchAction
            ? "SAIN:Action:Squad siege:Watching exit"
            : null;
    }

    // BigBrain can rebuild the action without changing the decision. Do not cancel the
    // other watches during that transition or show a watcher until execution resumes.
    internal void Stopped(BotComponent bot, bool sameDecision = false)
    {
        if (!executing.Remove(bot))
        {
            return;
        }
        if (!sameDecision)
        {
            End("watch-interrupted");
            return;
        }
        restarting[bot] = Time.time + .5f;
    }

    private bool RestartTimedOut()
    {
        foreach (var pending in restarting)
        {
            if (Time.time >= pending.Value)
            {
                return true;
            }
        }
        return false;
    }

    private void End(string reason)
    {
        if (building == null)
        {
            return;
        }
        // A sighting received during this watch cannot justify immediately restarting it.
        usedAt = Time.time;
        nextProbe = Time.time + 1f;
        foreach (var member in watches)
        {
            Log(member.Key, reason, target, member.Value.Exit.Id);
        }
        watches.Clear();
        executing.Clear();
        restarting.Clear();
        building = null;
    }

    private bool Refused(BotComponent bot, string id, string reason, string door)
    {
        if (reason != lastRefusal || Time.time >= nextReport)
        {
            Log(bot, reason, id, door);
            lastRefusal = reason;
            nextReport = Time.time + 10;
        }
        return false;
    }

    private static void Log(BotComponent bot, string stage, string contact, string exit)
    {
        GameWorldComponent.Instance?.TacticalJournal.Record(bot, "siege", stage, target: contact, detail: exit);
    }
}
