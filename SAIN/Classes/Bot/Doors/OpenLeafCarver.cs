#nullable enable
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using SAIN.SAINComponent.Classes.Mover;
using UnityEngine;
using UnityEngine.AI;

namespace SAIN.SAINComponent.Classes.Mover;

// OpenLeafCarver and BotPathData.TryUpdatePath, zzap remix 7.6.
// One instance belongs to one authoritative raid. No bot is needed to discover scene-open doors.
internal sealed class OpenLeafCarver
{
    private const float CheckInterval = 1f;
    private const float LateDiscovery = 60f;
    private const float RetryInterval = 5f;
    private const float CutLifetime = 60f;
    private const float ClearanceSquared = 2f * 2f;
    private const float PathRangeSquared = 2.5f * 2.5f;
    private const int CutsPerCheck = 16;
    private readonly Dictionary<Door, List<NavMeshDoorLink>> _linksByDoor = new();
    private readonly HashSet<Door> _enabledAtStart = new();
    private readonly List<NavMeshDoorLink> _waiting = new();
    private readonly List<NavMeshDoorLink> _gone = new();
    private readonly Dictionary<NavMeshDoorLink, (NavMeshObstacle open, NavMeshObstacle breached)> _carved = new();
    private readonly List<(float time, Vector3 middle)> _cuts = new();
    private readonly Dictionary<NavMeshObstacle, (bool enabled, bool carving, int links)> _owned = new();

    private sealed class PathStamp
    {
        public float Time;
    }

    private readonly ConditionalWeakTable<BotPathDataManual, PathStamp> _pathTimes = new();
    private readonly Action<string> _log;
    private readonly Func<BotDoorsController?> _resolveController;
    private readonly float _started;
    private float _nextCheck;
    private BotDoorsController? _controller;
    private List<NavMeshDoorLink>? _source;
    private readonly HashSet<NavMeshDoorLink> _registered = new();
    private readonly List<int> _unresolved = new();
    private int _sourceCount;
    private float _nextDiscovery;
    private bool _waitingReported;
    private int _activated;
    private int _closed;
    private int _repaths;
    private int _deferredNearby;
    private int _deferredReversed;

    internal bool HasCuts
    {
        get { return _cuts.Count != 0; }
    }

    internal OpenLeafCarver(float now, Action<string> log, Func<BotDoorsController?> resolveController)
    {
        _started = _nextCheck = now;
        _log = log;
        _resolveController = resolveController;
    }

    internal void Tick(float now, GameWorld world)
    {
        if (now < _nextCheck)
        {
            return;
        }
        _nextCheck = now + CheckInterval;
        bool firstDiscovery = _registered.Count == 0;
        Discover(now);
        if (firstDiscovery)
        {
            return;
        }

        foreach (var link in _carved.Keys)
        {
            if (link == null || link.Door == null || !Live(link.Door))
            {
                _gone.Add(link!); // Destroyed Unity objects still have a dictionary key.
            }
        }
        foreach (var link in _gone)
        {
            Close(link);
            if (link != null && link.Door != null && link.Door.DoorState == EDoorState.Open)
            {
                _waiting.Add(link);
            }
        }
        _gone.Clear();
        // Cuts are chronological. Unity applies a new cut on the following frame.
        int expired = 0;
        while (expired < _cuts.Count && now - _cuts[expired].time > CutLifetime)
        {
            expired++;
        }
        if (expired != 0)
        {
            _cuts.RemoveRange(0, expired);
        }

        int applied = 0;
        for (int i = _waiting.Count - 1; i >= 0 && applied < CutsPerCheck; i--)
        {
            var link = _waiting[i];
            if (link == null || link.Door == null || link.Door.DoorState != EDoorState.Open)
            {
                _waiting.RemoveAt(i);
                continue;
            }
            var door = link.Door;
            if (!Live(door))
            {
                continue;
            }
            if (
                door is not SlidingDoor
                && DoorMotion.Reversed(door.GetAngle(EDoorState.Shut), door.GetAngle(EDoorState.Open), door.CurrentAngle)
            )
            {
                _deferredReversed++;
                continue;
            }
            if (SomeoneNear(link.MidOpen, world))
            {
                _deferredNearby++;
                continue;
            }
            _waiting.RemoveAt(i);
            _carved.Add(link, (link.Carver_Opened, link.Carver_Breached));
            Acquire(link.Carver_Opened);
            Acquire(link.Carver_Breached);
            _cuts.Add((now, link.MidOpen));
            _activated++;
            applied++;
        }
    }

    private void Discover(float now)
    {
        if (now < _nextDiscovery)
        {
            return;
        }
        _nextDiscovery = now + (now - _started >= LateDiscovery || _registered.Count != 0 ? RetryInterval : CheckInterval);
        if (Singleton<IBotGame>.Instance != null)
        {
            if (_controller == null)
            {
                _controller = _resolveController();
            }
            if (_controller != null && _controller._navMeshDoorLinks is { } links)
            {
                if (!ReferenceEquals(_source, links) || links.Count < _sourceCount)
                {
                    _source = links;
                    _sourceCount = 0;
                    _unresolved.Clear();
                }
                int before = _registered.Count;
                for (int i = _unresolved.Count - 1; i >= 0; i--)
                {
                    if (Register(links[_unresolved[i]]))
                    {
                        _unresolved.RemoveAt(i);
                    }
                }
                for (; _sourceCount < links.Count; _sourceCount++)
                {
                    if (!Register(links[_sourceCount]))
                    {
                        _unresolved.Add(_sourceCount);
                    }
                }
                if (_registered.Count != before)
                {
                    _log(
                        $"SAIN open door leaves: {_registered.Count} links indexed, {_linksByDoor.Count} doors, {_waiting.Count} open links queued ({now - _started:F0}s)."
                    );
                }
            }
        }
        if (_registered.Count == 0 && !_waitingReported && now - _started >= LateDiscovery)
        {
            _waitingReported = true;
            _log("SAIN open door leaves: still waiting for initialized door links; retrying.");
        }
    }

    private bool Register(NavMeshDoorLink link)
    {
        if (link == null || link.Door == null || link.Carver_Opened == null)
        {
            return false;
        }
        if (_registered.Add(link))
        {
            var door = link.Door;
            if (!_linksByDoor.TryGetValue(door, out var group))
            {
                _linksByDoor.Add(door, group = new());
                door.OnDoorStateChanged += DoorChanged;
                if (door.enabled)
                {
                    _enabledAtStart.Add(door);
                }
            }
            group.Add(link);
            if (door.DoorState == EDoorState.Open)
            {
                _waiting.Add(link);
            }
        }
        return true;
    }

    private bool Live(Door door)
    {
        return door.gameObject.activeInHierarchy && (door.enabled || !_enabledAtStart.Contains(door));
    }

    private static bool SomeoneNear(Vector3 point, GameWorld world)
    {
        var players = world.AllAlivePlayersList;
        if (players != null)
        {
            for (int i = 0; i < players.Count; i++)
            {
                var player = players[i];
                if (player != null && (player.Position - point).sqrMagnitude < ClearanceSquared)
                {
                    return true;
                }
            }
        }
        return false;
    }

    private void DoorChanged(WorldInteractiveObject obj, EDoorState previous, EDoorState next)
    {
        if (obj is not Door door || !_linksByDoor.TryGetValue(door, out var links))
        {
            return;
        }
        foreach (var link in links)
        {
            if (next == EDoorState.Open)
            {
                if (link != null && !_carved.ContainsKey(link) && !_waiting.Contains(link))
                {
                    _waiting.Add(link);
                }
            }
            else
            {
                _waiting.Remove(link);
                Close(link);
            }
        }
    }

    private void Close(NavMeshDoorLink link)
    {
        if (!_carved.Remove(link, out var obstacles))
        {
            return;
        }
        Release(obstacles.open);
        Release(obstacles.breached);
        _closed++;
    }

    private void Acquire(NavMeshObstacle obstacle)
    {
        if (obstacle == null)
        {
            return;
        }
        if (_owned.TryGetValue(obstacle, out var state))
        {
            _owned[obstacle] = (state.enabled, state.carving, state.links + 1);
            return;
        }
        _owned.Add(obstacle, (obstacle.enabled, obstacle.carving, 1));
        obstacle.carving = true;
        obstacle.enabled = true;
    }

    private void Release(NavMeshObstacle obstacle)
    {
        if (ReferenceEquals(obstacle, null) || !_owned.TryGetValue(obstacle, out var state))
        {
            return;
        }
        if (state.links > 1)
        {
            _owned[obstacle] = (state.enabled, state.carving, state.links - 1);
            return;
        }
        _owned.Remove(obstacle);
        if (obstacle != null)
        {
            obstacle.carving = false;
            obstacle.enabled = false;
        }
    }

    internal void Stamp(BotPathDataManual path, float now)
    {
        _pathTimes.GetOrCreateValue(path).Time = now;
    }

    internal bool CrossesNewCut(BotPathDataManual path, Vector3 position, float now)
    {
        if (_cuts.Count == 0)
        {
            return false;
        }
        // A path created while configuration was loading predates the first cut.
        float madeAt = _pathTimes.TryGetValue(path, out var stamp) ? stamp.Time : float.NegativeInfinity;
        for (int c = _cuts.Count - 1; c >= 0; c--)
        {
            var cut = _cuts[c];
            if (cut.time < madeAt)
            {
                break;
            }
            if (cut.time >= now)
            {
                continue;
            }
            var from = position;
            for (int i = Math.Max(0, path.CurrentIndex); i < path.PathCorners.Count; i++)
            {
                var to = path.PathCorners[i].Position;
                var segment = to - from;
                float lengthSquared = segment.sqrMagnitude;
                float t = lengthSquared < .000001f ? 0 : Mathf.Clamp01(Vector3.Dot(cut.middle - from, segment) / lengthSquared);
                if ((from + segment * t - cut.middle).sqrMagnitude < PathRangeSquared)
                {
                    _repaths++;
                    return true;
                }
                from = to;
            }
        }
        return false;
    }

    internal void Dispose()
    {
        foreach (var door in _linksByDoor.Keys)
        {
            if (door != null)
            {
                door.OnDoorStateChanged -= DoorChanged;
            }
        }
        foreach (var pair in _owned)
        {
            if (pair.Key != null)
            {
                pair.Key.carving = pair.Value.carving;
                pair.Key.enabled = pair.Value.enabled;
            }
        }
        _owned.Clear();
        _linksByDoor.Clear();
        _waiting.Clear();
        _enabledAtStart.Clear();
        _gone.Clear();
        _carved.Clear();
        _cuts.Clear();
        _log(
            $"SAIN open door leaves: {_activated} cuts, {_closed} removed, {_repaths} stale paths, {_deferredNearby} actor deferrals, {_deferredReversed} reversed-leaf deferrals."
        );
    }
}
