using System.Collections.Generic;
using EFT;
using SAIN.Components;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.SquadPlay;

// One index per GameWorld. All squads share the cost of resolving acoustic portals.
internal sealed class SquadRoomIndex
{
    private readonly SiegeRoomCatalog _rooms = new();
    private readonly LocalDoorLookup _doors = new();
    private readonly Dictionary<SpatialAudioRoom, SiegeBuilding> _buildings = new();
    private List<NavMeshDoorLink> _links;
    private readonly Dictionary<(int, int), List<NavMeshDoorLink>> _byCell = new();
    private const float CellSize = 12f;

    private static int Cell(float coordinate)
    {
        return Mathf.FloorToInt(coordinate / CellSize);
    }

    internal void Nearby(Vector3 point, float radius, BotDoorsController controller, List<NavMeshDoorLink> found)
    {
        Requested = true;
        found.Clear();
        Refresh(controller);
        for (int x = Cell(point.x - radius); x <= Cell(point.x + radius); x++)
        {
            for (int z = Cell(point.z - radius); z <= Cell(point.z + radius); z++)
            {
                if (_byCell.TryGetValue((x, z), out var local))
                {
                    foreach (var link in local)
                    {
                        if (link != null && link.Door != null && (link.MidClose - point).sqrMagnitude <= radius * radius)
                        {
                            found.Add(link);
                        }
                    }
                }
            }
        }
    }

    private int _cursor;
    private int _lastSliceFrame = -1;
    private float _refreshed = float.NegativeInfinity;

    internal LocalDoorLookup Doors
    {
        get { return _doors; }
    }

    internal bool Complete
    {
        get { return _links != null && _cursor == _links.Count; }
    }

    internal bool Requested { get; private set; }

    internal void Refresh(BotDoorsController controller)
    {
        var current = controller?._navMeshDoorLinks;
        if (!ReferenceEquals(current, _links) || _cursor > (current?.Count ?? 0))
        {
            _links = current;
            _cursor = 0;
            _doors.Clear();
            _byCell.Clear();
            _buildings.Clear();
        }

        if (_links != null && _cursor < _links.Count && _lastSliceFrame != Time.frameCount)
        {
            _lastSliceFrame = Time.frameCount;
            int end = System.Math.Min(_cursor + 24, _links.Count);
            while (_cursor < end)
            {
                var link = _links[_cursor++];
                if (link == null || link.Door == null)
                {
                    continue;
                }

                _doors.Add(link.Door);
                var key = (Cell(link.MidClose.x), Cell(link.MidClose.z));
                if (!_byCell.TryGetValue(key, out var cell))
                {
                    _byCell[key] = cell = new();
                }

                cell.Add(link);
            }

            _buildings.Clear();
        }

        if (Time.time >= _refreshed + 1f)
        {
            _refreshed = Time.time;
            if (_rooms.Refresh())
            {
                _buildings.Clear();
            }
        }
    }

    internal SiegeBuilding Find(Vector3 point, BotDoorsController controller, out string reason, out string unresolved)
    {
        Requested = true;
        reason = "room-not-found";
        unresolved = null;
        Refresh(controller);
        var room = _rooms.RoomAt(point, out var miss);
        if (room == null)
        {
            if (GameWorldComponent.Instance?.TacticalJournal is { WritesActions: true })
            {
                unresolved = $"point={point} indexComplete={Complete} cause={miss}";
            }

            return null;
        }

        if (_buildings.TryGetValue(room, out var cached))
        {
            foreach (var exit in cached.Exits)
            {
                if (!exit.IsResolved(_doors, Complete))
                {
                    reason = "unresolved-exit-door";
                    unresolved = exit.Id;
                    return null;
                }
            }

            reason = "mapped";
            return cached;
        }

        var building = SiegeBuilding.Read(
            room,
            _doors,
            Complete,
            out reason,
            out unresolved,
            GameWorldComponent.Instance?.TacticalJournal is { WritesActions: true }
        );
        if (building != null)
        {
            foreach (var part in building.Rooms)
            {
                _buildings[part] = building;
            }
        }

        return building;
    }
}
