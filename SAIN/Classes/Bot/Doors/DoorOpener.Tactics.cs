using System.Collections.Generic;
using EFT;
using EFT.Interactive;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.Mover;

public partial class DoorOpener
{
    internal IReadOnlyList<DoorDataStruct> AllDoors
    {
        get { RefreshVoxelDoors(); return _allDoors; }
    }

    internal bool TryOpenDoorForTactic(DoorDataStruct data)
    {
        if (data.Door == null || data.Door.DoorState != EDoorState.Shut || !data.Door.Operatable
            || !InteractWithDoor(ref data, EInteractionType.Open))
            return false;
        RememberTransitInteraction(data, Time.time);
        return true;
    }
}
