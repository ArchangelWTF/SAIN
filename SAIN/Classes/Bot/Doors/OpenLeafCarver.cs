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
    private const float PathRangeSquared = 2.5f * 2.5f;
    private const int CutsPerCheck = 16;

    // Carving waits for the obstacle to sit still for half a second before it cuts
    private const float CutDelay = .75f;
    private const float RoomCheckDelay = 1.5f;
    private const float CutHeight = 2f;
    private const float DoorwayProbeDistance = .8f;
    private const float ProbeOffWall = .4f;
    private const float ProbeRange = .5f;
    private const float MaxExtraWalk = 4f;
    private readonly Dictionary<Door, List<NavMeshDoorLink>> _linksByDoor = new();
    private readonly HashSet<Door> _enabledAtStart = new();
    private readonly List<NavMeshDoorLink> _waiting = new();
    private readonly List<NavMeshDoorLink> _gone = new();
    private readonly Dictionary<NavMeshDoorLink, NavMeshObstacle> _carved = new();
    private readonly List<(NavMeshDoorLink link, float time)> _roomChecks = new();
    private readonly HashSet<NavMeshDoorLink> _withoutRoom = new();
    private readonly NavMeshPath _probePath = new();
    private readonly List<(float time, Vector3 middle)> _cuts = new();
    private readonly Dictionary<NavMeshObstacle, (bool enabled, bool carving, Vector3 center, Vector3 size, int links)> _owned = new();

    private sealed class PathStamp
    {
        public float Time;
    }

    private readonly ConditionalWeakTable<BotPathDataManual, PathStamp> _pathTimes = new();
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

    internal bool HasCuts
    {
        get { return _cuts.Count != 0; }
    }

    internal OpenLeafCarver(float now, Func<BotDoorsController?> resolveController)
    {
        _started = _nextCheck = now;
        _resolveController = resolveController;
    }

    internal void Tick(float now)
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
        CheckRoom(now);
        // Cuts are chronological. A path only counts as stale once its cut is in the navmesh.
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

            _waiting.RemoveAt(i);
            if (_withoutRoom.Contains(link) || !TryFindObstacle(link, out var obstacle))
            {
                continue;
            }

            _carved.Add(link, obstacle);
            Acquire(obstacle);
            _roomChecks.Add((link, now + RoomCheckDelay));
            _cuts.Add((now + CutDelay, link.MidOpen));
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

                if (_registered.Count != before && Logger.InfoEnabled)
                {
                    Logger.LogInfo(
                        $"SAIN open door leaves: {_registered.Count} links indexed, {_linksByDoor.Count} doors, {_waiting.Count} open links queued ({now - _started:F0}s)."
                    );
                }
            }
        }

        if (_registered.Count == 0 && !_waitingReported && now - _started >= LateDiscovery)
        {
            _waitingReported = true;
            Logger.LogInfo("SAIN open door leaves: still waiting for initialized door links; retrying.");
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

    // The link has an obstacle for each position of the leaf. The one the leaf now lies on is the one to cut.
    private static bool TryFindObstacle(NavMeshDoorLink link, out NavMeshObstacle obstacle)
    {
        obstacle = null!;
        var door = link.Door;
        if (!DoorSwingSpace.LeafFrame(door, out var local, out _))
        {
            return false;
        }

        var middle = door.transform.position + door.transform.rotation * local;
        float nearest = float.MaxValue;
        Consider(link.Carver_Opened, middle, ref nearest, ref obstacle);
        Consider(link.Carver_Breached, middle, ref nearest, ref obstacle);
        Consider(link.Carver_Closed, middle, ref nearest, ref obstacle);
        return obstacle != null;
    }

    private static void Consider(NavMeshObstacle candidate, Vector3 middle, ref float nearest, ref NavMeshObstacle obstacle)
    {
        if (candidate == null)
        {
            return;
        }

        var offset = candidate.transform.position - middle;
        offset.y = 0f;
        if (offset.sqrMagnitude < nearest)
        {
            nearest = offset.sqrMagnitude;
            obstacle = candidate;
        }
    }

    // A leaf that leaves no way past would close the room off, so its cut is taken back for the rest of the raid
    private void CheckRoom(float now)
    {
        for (int i = _roomChecks.Count - 1; i >= 0; i--)
        {
            var (link, time) = _roomChecks[i];
            if (time > now)
            {
                continue;
            }

            _roomChecks.RemoveAt(i);
            if (link != null && link.Door != null && _carved.ContainsKey(link) && !HasRoom(link.Door))
            {
                _withoutRoom.Add(link);
                Close(link);
            }
        }
    }

    private bool HasRoom(Door door)
    {
        if (!DoorSwingSpace.TryGetLeaf(door, out var hinge, out var shut, out var open))
        {
            return true;
        }

        var normal = open.normalized;
        var doorway = hinge + shut * .5f;
        if (!IsShortWalk(doorway + normal * DoorwayProbeDistance, doorway - normal * DoorwayProbeDistance))
        {
            return false;
        }

        // Along the wall on the side the leaf opened to, from in front of the doorway to past the hinge
        var offWall = normal * ProbeOffWall;
        return IsShortWalk(hinge + shut + offWall, hinge - shut + offWall);
    }

    // A probe that is not on the navmesh has nothing to reach, so it does not count against the door
    private bool IsShortWalk(Vector3 from, Vector3 to)
    {
        if (
            !NavMesh.SamplePosition(from, out var start, ProbeRange, NavMesh.AllAreas)
            || !NavMesh.SamplePosition(to, out var end, ProbeRange, NavMesh.AllAreas)
        )
        {
            return true;
        }

        if (
            !NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, _probePath)
            || _probePath.status != NavMeshPathStatus.PathComplete
        )
        {
            return false;
        }

        float length = 0f;
        var corners = _probePath.corners;
        for (int i = 1; i < corners.Length; i++)
        {
            length += Vector3.Distance(corners[i - 1], corners[i]);
        }

        return length <= Vector3.Distance(start.position, end.position) + MaxExtraWalk;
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
        if (!_carved.Remove(link, out var obstacle))
        {
            return;
        }

        Release(obstacle);
        _closed++;
    }

    private void Acquire(NavMeshObstacle obstacle)
    {
        if (_owned.TryGetValue(obstacle, out var state))
        {
            state.links++;
            _owned[obstacle] = state;
            return;
        }

        _owned.Add(obstacle, (obstacle.enabled, obstacle.carving, obstacle.center, obstacle.size, 1));
        // The game puts the obstacle at handle height, where it does not reach the floor it has to cut
        obstacle.center = new Vector3(0f, -.5f, 0f);
        obstacle.size = new Vector3(obstacle.size.x, CutHeight, obstacle.size.z);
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
            state.links--;
            _owned[obstacle] = state;
            return;
        }

        _owned.Remove(obstacle);
        if (obstacle != null)
        {
            obstacle.carving = false;
            obstacle.enabled = false;
            obstacle.center = state.center;
            obstacle.size = state.size;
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
                pair.Key.center = pair.Value.center;
                pair.Key.size = pair.Value.size;
            }
        }

        _owned.Clear();
        _linksByDoor.Clear();
        _waiting.Clear();
        _enabledAtStart.Clear();
        _gone.Clear();
        _carved.Clear();
        _cuts.Clear();
        _roomChecks.Clear();
        if (Logger.InfoEnabled)
        {
            Logger.LogInfo($"SAIN open door leaves: {_activated} cuts, {_closed} removed, {_repaths} stale paths, {_withoutRoom.Count} without room.");
        }
    }
}
