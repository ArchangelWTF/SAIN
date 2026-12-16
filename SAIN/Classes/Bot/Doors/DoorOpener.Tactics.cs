using System.Collections.Generic;
using EFT;
using EFT.Interactive;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.Mover;

public partial class DoorOpener
{
    private readonly List<NavMeshDoorLink> _nearby = new();
    private readonly List<DoorDataStruct> _tacticalDoors = new();

    internal IReadOnlyList<DoorDataStruct> NearbyDoors(Vector3 point, float radius)
    {
        var world = SAIN.Components.GameWorldComponent.Instance?.Doors;
        if (world == null)
        {
            return AllDoors;
        }

        _tacticalDoors.Clear();
        _tacticalDoors.AddRange(AllDoors);
        world.TacticalRooms.Nearby(point, radius + 2f, world.ResolveController(), _nearby);
        foreach (var link in _nearby)
        {
            if (!IsDoorOpenable(link.Door))
            {
                continue;
            }

            bool duplicate = false;
            foreach (var data in _tacticalDoors)
            {
                if (data.Link == link)
                {
                    duplicate = true;
                    break;
                }
            }

            if (!duplicate)
            {
                _tacticalDoors.Add(new DoorDataStruct(link));
            }
        }

        return _tacticalDoors;
    }

    internal IReadOnlyList<DoorDataStruct> AllDoors
    {
        get
        {
            RefreshVoxelDoors();
            return _allDoors;
        }
    }

    internal bool TryOpenDoorForTactic(DoorDataStruct data)
    {
        if (
            data.Door == null
            || data.Door.DoorState != EDoorState.Shut
            || !data.Door.Operatable
            || !InteractWithDoor(ref data, EInteractionType.Open)
        )
        {
            return false;
        }

        RememberTransitInteraction(data, Time.time);
        return true;
    }
}
