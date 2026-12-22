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
    private readonly Dictionary<BotComponent, (SiegeExit Exit, Vector3 Position)> _watches = new();
    private readonly HashSet<BotComponent> _executing = new();
    private readonly HashSet<BotComponent> _braking = new();
    private float _brakeUntil;
    private readonly List<BotComponent> _eligible = new();
    private readonly Dictionary<BotComponent, float> _restarting = new();
    private readonly Dictionary<string, float> _retrySighting = new();
    private SiegeBuilding _building;
    private SiegeBuilding _rolledBuilding;
    private readonly Dictionary<string, bool> _gaps = new();
    private string _rolledTarget;
    private float _lastSighting = float.NegativeInfinity;
    private readonly System.Random _random = new();

    internal System.Func<double> GapRoll { get; set; }

    private bool AllowGap(int index)
    {
        string exit = _rolledBuilding.Exits[index].Id;
        if (!_gaps.TryGetValue(exit, out bool allowed))
        {
            _gaps[exit] = allowed = (GapRoll?.Invoke() ?? _random.NextDouble()) < .35;
        }

        return allowed;
    }

    private string _target;
    private string _lastRefusal;
    private string _lastRefusalTarget;
    private string _lastContact;
    private float _usedAt = float.NegativeInfinity;
    private float _deadline;
    private float _nextCheck;
    private float _nextProbe;
    private float _nextReport;

    // Retain only the assigned contact during actual surveillance. Never refresh its evidence
    // or extend ordinary enemy memory once the watch ends.
    internal bool RetainsContact(BotComponent bot, string id, float now)
    {
        if (_building == null || _target != id || bot.GoalEnemy?.EnemyProfileId != id || !_watches.ContainsKey(bot))
        {
            return false;
        }

        if (now >= _deadline)
        {
            End("watch-expired");
            return false;
        }

        return _executing.Contains(bot) || _restarting.TryGetValue(bot, out var until) && now < until;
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

        if (_building != null)
        {
            if (Time.time >= _deadline)
            {
                End("watch-expired");
            }
            else if (RestartTimedOut())
            {
                End("watch-interrupted");
            }
            else if (Time.time >= _nextCheck)
            {
                _nextCheck = Time.time + .5f;
                if (
                    !Sighting(squad, _target, out var point, out _, continuing: true)
                    || !ReferenceEquals(_building, doors.TacticalRooms.Find(point + Vector3.up, doors.ResolveController(), out _, out _))
                )
                {
                    End("contact-lost");
                }
                else
                {
                    foreach (var entry in _watches)
                    {
                        if (
                            !Available(entry.Key, squad, _target)
                            || !AtPost(entry.Key, entry.Value.Position)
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

            return _watches.ContainsKey(bot);
        }

        var id = bot.GoalEnemy?.EnemyProfileId;
        if (
            id == null
            || Time.time < _nextProbe
            || _retrySighting.TryGetValue(id, out float retry) && Time.time < retry
            || !Available(bot, squad, id)
        )
        {
            return false;
        }

        // A teammate with an old or sound-only contact must not consume the whole
        // squad's geometry budget before another teammate can report a sighting.
        if (!Sighting(squad, id, out var known, out var stamp) || (id == _lastContact && stamp <= _usedAt + .05f))
        {
            _retrySighting[id] = Time.time + 1f;
            return false;
        }

        _nextProbe = Time.time + 1f;
        _retrySighting.Clear();
        var map = doors.TacticalRooms.Find(known + Vector3.up, doors.ResolveController(), out var reason, out var doorId);
        // Distinguish true map probes from the throttled refusal reports below.
        if (GameWorldComponent.Instance?.TacticalJournal is { WritesActions: true } journal)
        {
            journal.Record(bot, "siege-probe", reason, doorId, map?.Exits.Count ?? 0, id);
        }

        if (map == null)
        {
            return Refused(bot, id, reason, doorId);
        }

        _eligible.Clear();
        foreach (var member in squad.Members.Values)
        {
            if (Available(member, squad, id))
            {
                _eligible.Add(member);
            }
        }

        if (_rolledBuilding != map || _rolledTarget != id || stamp - _lastSighting > 15f)
        {
            _gaps.Clear();
            _rolledTarget = id;
            _rolledBuilding = map;
        }

        _lastSighting = stamp;
        if (_eligible.Count < 2)
        {
            return Refused(bot, id, "too-few-watchers", null);
        }

        var visible = new bool[map.Exits.Count, _eligible.Count];
        for (int i = 0; i < map.Exits.Count; i++)
        {
            for (int j = 0; j < _eligible.Count; j++)
            {
                visible[i, j] = map.Exits[i].VisibleFrom(_eligible[j].Transform.EyePosition, 35);
            }
        }

        var assigned = SiegeCoverage.Assign(visible, AllowGap);
        if (assigned == null)
        {
            return Refused(bot, id, "incomplete-exit-coverage", null);
        }

        _building = map;
        _target = _lastContact = id;
        _usedAt = stamp;
        _nextCheck = Time.time + .5f;
        _brakeUntil = Time.time + .75f;
        _deadline = Time.time + WatchDuration(squad.LeaderComponent?.Info.Personality);
        for (int i = 0; i < assigned.Length; i++)
        {
            if (assigned[i] < 0)
            {
                Log(bot, "unwatched-exit", id, map.Exits[i].Id);
                continue;
            }

            var member = _eligible[assigned[i]];
            _watches[member] = (map.Exits[i], member.Position);
            var velocity = member.Player.Velocity;
            if (velocity.x * velocity.x + velocity.z * velocity.z > 1f)
            {
                _braking.Add(member);
                // Squad members do not switch actions on the same frame. Stop
                // the previous route now, but let the watch own the speed cap.
                member.Mover.StopForSiege();
            }
            Log(member, "assigned", id, map.Exits[i].Id);
        }

        return _watches.ContainsKey(bot);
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

    private static bool WithinStoppingDistance(Vector3 offset) =>
        offset.sqrMagnitude <= 2.25f && System.Math.Abs(offset.y) <= .5f;

    private bool AtPost(BotComponent bot, Vector3 origin)
    {
        var offset = bot.Position - origin;
        if (offset.sqrMagnitude <= 1f)
        {
            return true;
        }

        // The first squad check can run just before the guard's last frame of
        // deceleration. Only a guard already slowing to a walk may finish that step.
        if (Time.time >= _brakeUntil || !_braking.Contains(bot) || !_executing.Contains(bot) || !WithinStoppingDistance(offset))
        {
            return false;
        }

        var velocity = bot.Player.Velocity;
        return velocity.x * velocity.x + velocity.z * velocity.z < 1f;
    }

    internal bool Watch(BotComponent bot, out Vector3 center)
    {
        center = default;
        if (!_watches.TryGetValue(bot, out var watch))
        {
            return false;
        }

        center = watch.Exit.Center;
        _restarting.Remove(bot);
        if (_executing.Add(bot))
        {
            Log(bot, "watching", _target, watch.Exit.Id);
        }
        else if (Time.time < _brakeUntil && _braking.Contains(bot))
        {
            // EFT still decelerates after a stop. Anchor once at rest.
            // Rebuilding the action cannot rearm this.
            var velocity = bot.Player.Velocity;
            var offset = bot.Position - watch.Position;
            if (!WithinStoppingDistance(offset))
            {
                _braking.Remove(bot);
            }
            else if (velocity.x * velocity.x + velocity.z * velocity.z < .09f)
            {
                _braking.Remove(bot);
                _watches[bot] = (watch.Exit, bot.Position);
            }
        }

        return true;
    }

    internal string Display(BotComponent bot)
    {
        return _executing.Contains(bot) && bot.BotActivation.CurrentAction is Layers.Combat.Squad.SiegeWatchAction
            ? "SAIN:Action:Squad siege:Watching exit"
            : null;
    }

    // BigBrain can rebuild the action without changing the decision. Do not cancel the
    // other watches during that transition or show a watcher until execution resumes.
    internal void Stopped(BotComponent bot, bool sameDecision = false)
    {
        if (!_executing.Remove(bot))
        {
            return;
        }

        if (!sameDecision)
        {
            End("watch-interrupted");
            return;
        }

        _restarting[bot] = Time.time + .5f;
    }

    private bool RestartTimedOut()
    {
        foreach (var pending in _restarting)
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
        if (_building == null)
        {
            return;
        }

        // A sighting received during this watch cannot justify immediately restarting it.
        _usedAt = Time.time;
        _nextProbe = Time.time + 1f;
        foreach (var member in _watches)
        {
            Log(member.Key, reason, _target, member.Value.Exit.Id);
        }

        _watches.Clear();
        _braking.Clear();
        _executing.Clear();
        _restarting.Clear();
        _building = null;
    }

    private bool Refused(BotComponent bot, string id, string reason, string door)
    {
        if (reason != _lastRefusal || id != _lastRefusalTarget || Time.time >= _nextReport)
        {
            Log(bot, reason, id, door);
            _lastRefusal = reason;
            _lastRefusalTarget = id;
            _nextReport = Time.time + 10;
        }

        return false;
    }

    private static void Log(BotComponent bot, string stage, string contact, string exit)
    {
        GameWorldComponent.Instance?.TacticalJournal.Record(bot, "siege", stage, target: contact, detail: exit);
    }
}
