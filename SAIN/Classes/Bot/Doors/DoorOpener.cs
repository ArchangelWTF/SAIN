using System.Collections.Generic;
using EFT;
using EFT.Interactive;
using SAIN.Components;
using SAIN.Helpers;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.Mover;

public partial class DoorOpener : BotComponentClassBase
{
    public bool Interacting { get; private set; }

    private float _orphanedInteractionSince = -1f;

    // EFT normally ends its own interaction in UpdateDoorInteractionStatus.
    // The native mover can stop ticking when a combat layer takes ownership.
    internal void ReconcileNativeInteraction(float now)
    {
        var native = BotOwner.DoorOpener;
        if (
            native?.Interacting != true
            || Interacting
            || ProtectEntryPath
            || InNativeDoorAnimation()
            || BotOwner.Mover.CurrentState == EBotMoverState.NearDoor
            || ActiveDoor.Door?.DoorState is EDoorState.Interacting or EDoorState.Breaching
        )
        {
            _orphanedInteractionSince = -1f;
            return;
        }

        if (_orphanedInteractionSince < 0f)
        {
            _orphanedInteractionSince = now;
        }

        if (now - _orphanedInteractionSince < 3f)
        {
            return;
        }

        _orphanedInteractionSince = -1f;
        native.UpdateDoorInteractionStatus();
    }

    public EInteractionType InteractionType { get; private set; }

    public DoorOpener(BotComponent sain)
        : base(sain)
    {
        TickRequirement = ESAINTickState.OnlyNoSleep;
    }

    private const float DOOR_UPDATE_INTERVAL = 0.5f;

    private List<DoorDataStruct> _interactionDoors { get; } = [];
    private List<DoorDataStruct> _allDoors { get; } = [];
    public NavGraphVoxelSimple CurrentVoxel { get; private set; }

    public bool TryInteractWithDoor(EInteractionType interactionType, float time, DoorDataStruct data)
    {
        bool allowed = true;
        if (interactionType == EInteractionType.Close)
        {
            CheckClosingRequest(data, ref allowed);
        }

        return allowed && TryUseDoor(interactionType, time, data);
    }

    private bool TryUseDoor(EInteractionType interactionType, float time, DoorDataStruct data)
    {
        if (!IsSwingFree(data.Door, interactionType, time))
        {
            return false;
        }

        if (!InteractWithDoor(ref data, interactionType))
        {
#if DEBUG
            Logger.LogDebug($"[{Bot.name}]:[{data.Door.Id}] failed to interact with door");
#endif
            Clear();
            return false;
        }

        _interactionDoors[_interactionDoorIndex] = data;
        RememberTransitInteraction(data, time);
        Interacting = true;
        ActiveDoor = data;
        InteractionType = interactionType;
        _doorInteractionEndTime = time + (IsDoorPullOpen(data, Bot.NavMeshPosition) ? 1.25f : 1f);
        return true;
    }

    public DoorDataStruct GetActiveDoor()
    {
        if (_interactionDoors.Count > 0 && _interactionDoorIndex < _interactionDoors.Count)
        {
            return _interactionDoors[_interactionDoorIndex];
        }

        return ActiveDoor;
    }

    public bool SelectDoor(out EInteractionType interactionType, out DoorDataStruct currentDoor, IBotPathData pathData)
    {
        const float RAY_LENGTH = 3f;
        Vector3 botPosition = Bot.Position;
        float time = Time.time;
        TickDoorMaintenance(pathData, time);
        StepOutTarget = null;
        WaitingForSwing = false;

        if (Interacting)
        {
            if (_doorInteractionEndTime < time && !IsSwinging(ActiveDoor, time))
            {
                Clear();

                interactionType = EInteractionType.Open; // Default to open if interaction is done
                currentDoor = default;
                return false;
            }
            else
            {
                StayClearOfSwing();
                interactionType = InteractionType;
                currentDoor = _interactionDoors[_interactionDoorIndex];
                return true;
            }
        }

        bool transitApplies = TransitAppliesTo(pathData);
        SearchForDoors(botPosition, time, transitApplies ? _routeDoor : null);

        if (_interactionDoors.Count == 0 || SuppressDoorSelection(pathData))
        {
            interactionType = EInteractionType.Open; // Default to open if no doors found
            currentDoor = ActiveDoor;
            return false;
        }

        CornerMoveData moveData = pathData.CurrentCornerMoveData;
        Ray ray = new() { origin = botPosition + Vector3.up, direction = moveData.CornerDirectionFromBotNormal * RAY_LENGTH };

        DoorDataStruct data = ActiveDoor;
        bool selected = RaycastToDoors(out interactionType, ref data, out int index, RAY_LENGTH, ray, _interactionDoors);
        if (transitApplies)
        {
            selected = SelectTransitDoor(selected, ref interactionType, ref data, ref index, time);
        }

        if (selected && interactionType == EInteractionType.Close)
        {
            CheckClosingSelection(data, pathData, ref selected);
        }

        if (!selected)
        {
            currentDoor = ActiveDoor;
            return false;
        }

        _interactionDoorIndex = index;
        _interactionDoors[index] = data;
        if (TrySelectTacticalEntry(data, interactionType, pathData))
        {
            currentDoor = default;
            return false;
        }

        //bool value = TryInteractWithDoor(interactionType, time, ref data);
        currentDoor = data;
        return true;
    }

    private void Clear()
    {
        Interacting = false;
        _interactionDoorIndex = 0;
        ActiveDoor = new();
        _doorInteractionEndTime = 0;
        InteractionType = EInteractionType.Open;
    }

    private int _interactionDoorIndex;

    private void SearchForDoors(Vector3 botPosition, float time, NavMeshDoorLink transitDoor)
    {
        if (_nextDoorUpdateTime < time)
        {
            _nextDoorUpdateTime = time + DOOR_UPDATE_INTERVAL;
            BotOwner.AIData.SetPosToVoxel(botPosition);

            RefreshVoxelDoors();

            _interactionDoors.Clear();
            for (int i = 0; i < _allDoors.Count; i++)
            {
                DoorDataStruct door = _allDoors[i];
                door.ManualUpdate(botPosition, useTransitRange: transitDoor != null && door.Link == transitDoor);
                if (door.InRangeToInteract(door.Door) && door.CanInteractByTime(time))
                {
                    _interactionDoors.Add(door);
                }

                _allDoors[i] = door;
            }
        }
    }

    private void RefreshVoxelDoors()
    {
        var voxel = BotOwner.VoxelesPersonalData.CurVoxel;
        if (ReferenceEquals(CurrentVoxel, voxel))
        {
            return;
        }

        CurrentVoxel = voxel;
        _allDoors.Clear();
        if (voxel == null)
        {
            return;
        }

        foreach (var link in voxel.DoorLinks)
        {
            if (link?.Door != null && IsDoorOpenable(link.Door))
            {
                _allDoors.Add(new DoorDataStruct(link));
            }
        }
    }

    private static bool FindDoorFromCollider(Collider collider, out DoorDataStruct data, out int index, List<DoorDataStruct> doors)
    {
        if (collider == null)
        {
            data = default;
            index = -1;
            return false;
        }

        data = default;
        var physicalDoor = collider.GetComponentInParent<Door>();
        var hitLink = collider.GetComponent<NavMeshDoorLink>();
        for (index = 0; index < doors.Count; index++)
        {
            data = doors[index];
            if (data.Door.Collider == collider || physicalDoor != null && physicalDoor == data.Door)
            {
                return true;
            }

            if (hitLink != null && hitLink == data.Link)
            {
                Logger.LogDebug($"Found NavMeshDoorLink from collider");
                return true;
            }
        }

        return false;
    }

    private static bool RaycastToDoors(
        out EInteractionType interactionType,
        ref DoorDataStruct data,
        out int index,
        float RAY_LENGTH,
        Ray ray,
        List<DoorDataStruct> doors
    )
    {
        const float SPHERECAST_RADIUS = 0.15f;
        const float SPHERECAST_DISTANCE = 1.5f;
        if (Physics.SphereCast(ray, SPHERECAST_RADIUS, out RaycastHit hit, SPHERECAST_DISTANCE, LayersMaskController.PlayerStaticDoorMask))
        {
#if DEBUG
            DebugGizmos.DrawLine(ray.origin, hit.point, Color.red, 0.25f, 30f, true);
#endif
            if (FindDoorFromCollider(hit.collider, out data, out index, doors))
            {
#if DEBUG
                Logger.LogDebug($"Found door from hit collider [PlayerStaticDoorMask] [{hit.collider.name}]");
#endif
                if (data.Door.DoorState == EDoorState.Open)
                {
                    interactionType = EInteractionType.Close;
                    return true;
                }

                if (data.Door.DoorState == EDoorState.Shut)
                {
                    interactionType = EInteractionType.Open;
                    return true;
                }
            }
            else
            {
                //Logger.LogDebug($"Failed to find door, but we hit something on [PlayerStaticDoorMask] [{hit.collider.name}]");
            }
        }

        if (Physics.SphereCast(ray, SPHERECAST_RADIUS, out hit, SPHERECAST_DISTANCE, 1 << LayersMaskController.DoorLayer))
        {
            DebugGizmos.DrawLine(ray.origin, hit.point, Color.red, 0.25f, 30f, true);
            if (FindDoorFromCollider(hit.collider, out data, out index, doors))
            {
#if DEBUG
                Logger.LogDebug($"Found door from hit collider [DoorLayer] [{hit.collider.name}]");
#endif
                if (data.Door.DoorState == EDoorState.Open)
                {
                    interactionType = EInteractionType.Close;
                    return true;
                }

                if (data.Door.DoorState == EDoorState.Shut)
                {
                    interactionType = EInteractionType.Open;
                    return true;
                }
            }
            else
            {
                //Logger.LogDebug($"Failed to find door, but we hit something on [DoorLayer] [{hit.collider.name}]");
            }
        }

        for (index = 0; index < doors.Count; index++)
        {
            data = doors[index];
            if (data.CurrentSqrMagnitude > RAY_LENGTH * RAY_LENGTH)
            {
                continue;
            }

            if (!CanInteract(data.Link))
            {
                continue;
            }

            Collider doorCollider = data.Door.Collider;
            if (doorCollider == null)
            {
                continue;
            }

            if (doorCollider.Raycast(ray, out hit, SPHERECAST_DISTANCE))
            {
#if DEBUG
                Logger.LogDebug($"hit door  [Door.collider.Raycast]");
                DebugGizmos.DrawLine(ray.origin, hit.point, Color.red, 0.25f, 30f, true);
#endif
                if (data.Door.DoorState == EDoorState.Open)
                {
                    interactionType = EInteractionType.Close;
                    return true;
                }

                if (data.Door.DoorState == EDoorState.Shut)
                {
                    interactionType = EInteractionType.Open;
                    return true;
                }
            }
        }

        interactionType = EInteractionType.Open; // Default to open if no doors found
        return false;
    }

    private static bool IsDoorOpenable(Door door)
    {
        if (!door.enabled || !door.gameObject.activeInHierarchy || !door.Operatable)
        {
            return false;
        }

        //if (!ModDetection.ProjectFikaLoaded &&
        //    GlobalSettingsClass.Instance.General.Doors.DisableAllDoors &&
        //    GameWorldComponent.Instance.Doors.DisableDoor(door))
        //{
        //    return false;
        //}
        return true;
    }

    private float _nextDoorUpdateTime;

    private static bool CanInteract(NavMeshDoorLink link)
    {
        if (!link.ShallInteract())
        {
            return false;
        }

        if (!link.Door.enabled || !link.Door.gameObject.activeInHierarchy || !link.Door.Operatable)
        {
            return false;
        }

        return true;
    }

    private bool InteractWithDoor(ref DoorDataStruct data, EInteractionType type)
    {
        if (data.Door == null)
        {
            return false;
        }

        switch (data.Door.DoorState)
        {
            case EDoorState.Shut:
                data.LastCloseTime = Time.time;
                break;

            case EDoorState.Open:
                data.LastOpenTime = Time.time;
                break;

            default:
                return false;
        }

        data.LastInteractTime = Time.time;
        Player.MovementContext.ResetCanUsePropState();
        var interactionResult = Door.Interact(Player, type);
        if (interactionResult.Succeeded)
        {
            //Logger.LogDebug("Success");
            switch (type)
            {
                case EInteractionType.Breach:
                    Player.StartInteraction(data.Door, interactionResult.Value, null);
                    break;

                default:
                    Player.ExecuteInteraction(data.Door, interactionResult.Value);
                    break;
            }

            RecordSuccessfulDoorRequest(data, type);
            return true;
        }

        return false;
    }

    public bool ShallKickOpen(Door door, EInteractionType Etype)
    {
        if (Etype != EInteractionType.Open)
        {
            return false;
        }

        if (!WantToKick())
        {
            return false;
        }

        var breakInParameters = door.GetBreakInParameters(Bot.Position);
        return door.BreachSuccessRoll(breakInParameters.InteractionPosition);
    }

    private bool WantToKick()
    {
        var enemy = Bot.GoalEnemy;
        if (enemy != null)
        {
            if (Bot.Info.PersonalitySettings.General.KickOpenAllDoors)
            {
                return true;
            }

            if (BotOwner.Memory.IsUnderFire)
            {
                return true;
            }

            float? timeSinceSeen = enemy.TimeSinceSeen;
            if (timeSinceSeen != null)
            {
                if (timeSinceSeen.Value < 3f)
                {
                    return true;
                }

                if (timeSinceSeen.Value < 5f && enemy.InLineOfSight)
                {
                    return true;
                }
            }
        }

        return false;
    }

    public static bool IsDoorPullOpen(DoorDataStruct doorData, Vector3 botPosition)
    {
        Vector3 doorOpenPos = doorData.Link.Open2;
        Vector3 doorPos = doorData.Link.transform.position;
        Vector3 openDirection = (doorOpenPos - doorPos).normalized;
        Vector3 botDirection = (botPosition - doorPos).normalized;
        float dotProduct = Vector3.Dot(openDirection, botDirection);
        return dotProduct > 0;
    }

    public DoorDataStruct ActiveDoor = new();

    partial void ResetDoorMaintenance();

    partial void CheckClosingSelection(DoorDataStruct data, IBotPathData path, ref bool allowed);

    partial void CheckClosingRequest(DoorDataStruct data, ref bool allowed);

    partial void RecordSuccessfulDoorRequest(DoorDataStruct data, EInteractionType type);

    partial void TickDoorMaintenance(IBotPathData path, float time);

    private float _doorInteractionEndTime;
}
