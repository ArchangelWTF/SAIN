using System.Collections.Generic;
using EFT;
using SAIN.Components;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.SquadPlay;

// One index per GameWorld. All squads share the cost of resolving acoustic portals.
internal sealed class SquadRoomIndex
{
    private readonly SiegeRoomCatalog rooms = new();
    private readonly LocalDoorLookup doors = new();
    private readonly Dictionary<SpatialAudioRoom, SiegeBuilding> buildings = new();
    private List<NavMeshDoorLink> links;
    private int cursor, lastSliceFrame = -1;
    private float refreshed = float.NegativeInfinity;
    internal LocalDoorLookup Doors => doors;
    internal bool Complete => links != null && cursor == links.Count;
    internal bool Requested { get; private set; }

    internal void Refresh(BotDoorsController controller)
    {
        var current = controller?._navMeshDoorLinks;
        if (!ReferenceEquals(current, links) || cursor > (current?.Count ?? 0))
        {
            links = current;
            cursor = 0;
            doors.Clear();
            buildings.Clear();
        }
        if (links != null && cursor < links.Count && lastSliceFrame != Time.frameCount)
        {
            lastSliceFrame = Time.frameCount;
            int end = System.Math.Min(cursor + 24, links.Count);
            while (cursor < end)
            {
                var link = links[cursor++];
                if (link != null && link.Door != null) doors.Add(link.Door);
            }
            buildings.Clear();
        }
        if (Time.time >= refreshed + 1f)
        {
            refreshed = Time.time;
            if (rooms.Refresh()) buildings.Clear();
        }
    }

    internal SiegeBuilding Find(Vector3 point,BotDoorsController controller,out string reason,out string unresolved)
    {
        Requested = true;
        reason = "room-not-found"; unresolved = null;
        Refresh(controller);
        var room = rooms.RoomAt(point);
        if (room == null) return null;
        if (buildings.TryGetValue(room,out var cached))
        {
            foreach (var exit in cached.Exits)
                if (!exit.IsResolved(doors,Complete)) { reason="unresolved-exit-door"; unresolved=exit.Id; return null; }
            reason="mapped";
            return cached;
        }
        var building = SiegeBuilding.Read(room,doors,Complete,out reason,out unresolved);
        if (building != null)
            foreach (var part in building.Rooms) buildings[part]=building;
        return building;
    }
}
