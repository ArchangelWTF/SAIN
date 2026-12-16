using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using SAIN.Interop;
using SAIN.Preset.Shared.GlobalSettings;
using SAIN.SAINComponent.Classes.Mover;
using UnityEngine;

namespace SAIN.Components;

public class DoorHandler : GameWorldBase, IGameWorldClass
{
    public event Action<Door, EDoorState, bool> OnDoorStateChanged;

    public event Action<bool> OnDoorsDisabled;

    public DoorHandler(GameWorldComponent component)
        : base(component) { }

    private readonly Dictionary<Collider, bool> _coverDoorParts = new();

    internal bool IsDoorCover(Collider collider)
    {
        if (collider == null)
        {
            return false;
        }
        if (_coverDoorParts.TryGetValue(collider, out bool cached))
        {
            return cached;
        }

        bool isDoor = collider.GetComponentInParent<Door>() != null;
        var parent = collider.transform.parent;
        if (!isDoor && parent != null)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                var sibling = parent.GetChild(i).GetComponent<Door>();
                if (sibling == null || (sibling.transform.position - collider.bounds.center).sqrMagnitude >= 2.25f)
                {
                    continue;
                }
                isDoor = true;
                break;
            }
        }
        _coverDoorParts.Add(collider, isDoor);
        return isDoor;
    }

    private OpenLeafCarver _openLeaves;
    private BotDoorsController _controller;
    private float _nextControllerSearch;

    internal OpenLeafCarver OpenLeaves
    {
        get { return _openLeaves; }
    }

    internal SAINComponent.Classes.SquadPlay.SquadRoomIndex TacticalRooms { get; } = new();

    internal BotDoorsController ResolveController()
    {
        if (_controller != null || Time.time < _nextControllerSearch)
        {
            return _controller;
        }
        _nextControllerSearch = Time.time + 5;
        return _controller = UnityEngine.Object.FindObjectOfType<BotDoorsController>();
    }

    public void Init() { }

    public void ManualUpdate(float currentTime, float deltaTime)
    {
        checkDoors();
        var world = Singleton<EFT.GameWorld>.Instance;
        var settings = SAINPlugin.LoadedPreset?.GlobalSettings?.General;
        if (TacticalRooms.Requested && !TacticalRooms.Complete)
        {
            TacticalRooms.Refresh(ResolveController());
        }
        if (
            settings?.Doors.CarveOpenDoorLeaves == true
            && !settings.Doors.DisableAllDoors
            && world != null
            && !BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey("com.chazut.comet")
            && (!ModDetection.ProjectFikaLoaded || ModDetection.FikaInterop.IsServer())
        )
        {
            _openLeaves ??= new OpenLeafCarver(currentTime, message => Logger.LogInfo(message), ResolveController);
            _openLeaves.Tick(currentTime, world);
        }
        else if (_openLeaves != null)
        {
            _openLeaves.Dispose();
            _openLeaves = null;
        }
    }

    public void Dispose()
    {
        _openLeaves?.Dispose();
        _openLeaves = null;
        _controller = null;
        _coverDoorParts.Clear();
        DoorMotionNetwork.Clear();
        foreach (var door in _doorsWithTriggers)
        {
            var collider = door.Value?.gameObject?.GetComponent<SphereCollider>();
            if (collider != null)
            {
                GameObject.Destroy(collider);
            }
            GameObject.Destroy(door.Value);
        }
        _doorsWithTriggers.Clear();
    }

    public void ChangeDoorState(Door door, EDoorState state, bool shallInvert)
    {
        if (shallInvert)
        {
            door.OpenAngle = -door.OpenAngle;
        }

        door.SetDoorState(state);
        OnDoorStateChanged?.Invoke(door, state, shallInvert);

        if (shallInvert)
        {
            door.OpenAngle = -door.OpenAngle;
        }
    }

    public void HostDisabledDoors(bool value)
    {
        _doorsDisabledByHost = value;
    }

    private void checkDoors()
    {
        if (Singleton<IBotGame>.Instance == null)
        {
            return;
        }

        bool shallDisable = _doorsDisabledByHost || GlobalSettingsClass.Instance.General.Doors.DisableAllDoors;

        if (!_doorsDisabled && shallDisable)
        {
            OnDoorsDisabled?.Invoke(true);
            _doorsDisabled = true;
            disableDoors();
            return;
        }
        if (_doorsDisabled && !shallDisable)
        {
            OnDoorsDisabled?.Invoke(false);
            _doorsDisabled = false;
            enableDoors();
            return;
        }
    }

    public bool DisableDoor(Door door)
    {
        // We don't support doors that don't start open/closed
        if (door.DoorState != EDoorState.Open && door.DoorState != EDoorState.Shut)
        {
            return false;
        }

        // We don't support non-operatable doors
        if (!door.Operatable || !door.enabled)
        {
            return false;
        }

        // We don't support doors that aren't on the "Interactive" layer
        if (door.gameObject.layer != LayersMaskController.InteractiveLayer)
        {
            return false;
        }

        door.gameObject.SmartDisable();
        door.enabled = false;
        _disabledDoors.Add(door.Id, door);
        return true;
    }

    private void disableDoors()
    {
        int doorCount = 0;
        // Code taken from Drakia's Door Randomizer Mod
        UnityEngine
            .Object.FindObjectsOfType<Door>()
            .ExecuteForEach(door =>
            {
                if (DisableDoor(door))
                {
                    doorCount++;
                }
            });

        _doorsDisabled = true;
        Logger.LogDebug($"Disabled Doors: {doorCount}");
    }

    private void enableDoors()
    {
        int doorCount = 0;
        foreach (var door in _disabledDoors)
        {
            door.Value.gameObject.SmartEnable();
            door.Value.enabled = true;
            doorCount++;
        }
        _disabledDoors.Clear();
        _doorsDisabled = false;
        Logger.LogDebug($"Enabled Doors: {doorCount}");
    }

    private bool _doorsDisabled;
    private readonly Dictionary<string, Door> _disabledDoors = new();
    private readonly Dictionary<int, GameObject> _doorsWithTriggers = new();

    private bool _doorsDisabledByHost;
}
