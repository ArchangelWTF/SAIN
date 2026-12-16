using System;
using System.Runtime.CompilerServices;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using SAIN.Interop;
using SAIN.Preset.Shared.GlobalSettings.Categories.General;
using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace SAIN.SAINComponent.Classes.Mover;

public partial class DoorOpener
{
    internal sealed class DoorHistory
    {
        internal int Generation;
        internal int ConsumedGeneration = -1;
        internal float RetryAfter;
        internal readonly ConditionalWeakTable<object, OpenStamp> SquadOpens = new();
    }

    internal sealed class OpenStamp
    {
        internal float Time;
    }

    private static readonly ConditionalWeakTable<Door, DoorHistory> _histories = new();
    private static readonly DoorTransitBudget _maintenanceBudget = new();
    private static readonly bool _fikaPresent = BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey("com.fika.core");

    private static DoorSettings DoorOptions
    {
        get { return SAINPlugin.LoadedPreset.GlobalSettings.General.Doors; }
    }

    private object SquadKey
    {
        get { return (object)BotOwner.BotsGroup ?? Bot; }
    }

    internal static DoorHistory History(Door door)
    {
        return _histories.GetOrCreateValue(door);
    }

    internal static void AdvanceDoorGeneration(WorldInteractiveObject door)
    {
        if (door is Door hinged && _histories.TryGetValue(hinged, out var history))
        {
            ++history.Generation;
        }
    }

    private bool DoorScope
    {
        get { return Bot.SAINLayersActive && TacticalRoleScope.Supports(Bot) && TacticalIntegration.Allows(Bot); }
    }

    internal static bool CanSyncDoor(Door door)
    {
        return !_fikaPresent || (!door.ForceLocalInteraction && DoorMotionNetwork.Ready?.Invoke() == true);
    }

    private bool IsUsablePath(BotPathDataManual path)
    {
        return path != null
            && ReferenceEquals(Bot.Mover.ActivePath, path)
            && path.Moving
            && !path.CancelRequested
            && !path.PausedRequested
            && path.CurrentIndex >= 0
            && path.PathCorners != null
            && path.CurrentIndex < path.PathCorners.Count
            && path.PathCorners.Count <= 128;
    }

    private bool DoorBusy(Door door, int linkId, bool ignoreOwnAnimation)
    {
        if (Bot.DoorTactic?.DoorReservedByAnother(linkId) == true)
        {
            return true;
        }
        var actors = Singleton<GameWorld>.Instance?.AllAlivePlayersList;
        if (actors == null || actors.Count > 256)
        {
            return true;
        }
        foreach (var actor in actors)
        {
            if (
                actor != null
                && !(ignoreOwnAnimation && actor == Player)
                && actor.MovementContext?.CurrentState != null
                && actor.MovementContext.InteractionInfo.WorldInteractiveObject == door
                && actor.CurrentStateName
                    is EPlayerState.Approach
                        or EPlayerState.BreachDoor
                        or EPlayerState.DoorInteraction
                        or EPlayerState.DoorInteractionZombieState
            )
            {
                return true;
            }
        }
        return false;
    }

    private DoorMaintenanceObservers _maintenanceObservers;

    public event Action<string, string, string> OnDoorMaintenance
    {
        add { System.Threading.LazyInitializer.EnsureInitialized(ref _maintenanceObservers).Subscribe(value); }
        remove { _maintenanceObservers?.Unsubscribe(value); }
    }

    private void ObserveDoor(string feature, Door door, string phase)
    {
        _maintenanceObservers?.Publish(feature, door == null ? null : door.Id, phase);
    }

    private Door _closeSelection;
    private int _selectionFrame;
    private BotPathDataManual _selectedPath;
    private float _selectionPathStart;
    private object _selectionAction;

    partial void CheckClosingSelection(DoorDataStruct data, IBotPathData path, ref bool allowed)
    {
        _closeSelection = null;
        if (!DoorScope)
        {
            return;
        }
        var route = path as BotPathDataManual;
        string why = ClosingRefusal(data, route);
        allowed = why == null;
        if (allowed)
        {
            _closeSelection = data.Door;
            _selectionFrame = Time.frameCount;
            _selectedPath = route;
            _selectionPathStart = path.TimeStarted;
            _selectionAction = Bot.CurrentAction;
        }
        ObserveDoor("C05", data.Door, why ?? "selected");
    }

    private string ClosingRefusal(DoorDataStruct data, BotPathDataManual route)
    {
        var d = data.Door;
        if (!DoorOptions.CloseBlockingDoors)
        {
            return "disabled";
        }
        if (!CanClosePhysicalLeaf(d, data.Link))
        {
            return "unavailable";
        }
        if (!CanSyncDoor(d))
        {
            return "network-unverified";
        }
        if (!IsUsablePath(route))
        {
            return "route-changed";
        }
        if (Bot.DoorTactic?.Active == true || DoorBusy(d, data.Id, false))
        {
            return "reserved";
        }
        if (DoorMotion.Reversed(d.GetAngle(EDoorState.Shut), d.GetAngle(EDoorState.Open), d.CurrentAngle))
        {
            return "reversed";
        }
        var h = History(d);
        if (Time.time < h.RetryAfter)
        {
            return "retry-cooldown";
        }
        if (h.SquadOpens.TryGetValue(SquadKey, out var opened) && Time.time - opened.Time < DoorOptions.DoorOpenGrace)
        {
            return "squad-open-grace";
        }
        return null;
    }

    partial void CheckClosingRequest(DoorDataStruct data, ref bool allowed)
    {
        if (_closeSelection == null || _closeSelection != data.Door)
        {
            return; // A tactical close uses its own decision.
        }
        _closeSelection = null;
        string why =
            _selectionFrame != Time.frameCount
            || !DoorScope
            || !ReferenceEquals(_selectionAction, Bot.CurrentAction)
            || _selectedPath.TimeStarted != _selectionPathStart
                ? "route-changed"
                : ClosingRefusal(data, _selectedPath);
        if (why == null)
        {
            if (_maintenanceBudget.TryBegin(Time.timeAsDouble, Player.GetInstanceID()))
            {
                long start = Stopwatch.GetTimestamp();
                try
                {
                    why = ClosingGeometry(data, _selectedPath);
                }
                finally
                {
                    _maintenanceBudget.Charge(Stopwatch.GetTimestamp() - start);
                }
            }
            else
            {
                why = "budget-deferred";
            }
        }
        allowed = why == null;
        ObserveDoor("C05", data.Door, why ?? "clear-to-close");
        if (allowed)
        {
            History(data.Door).RetryAfter = Time.time + DoorOptions.DoorCloseRetry;
        }
    }

    private string ClosingGeometry(DoorDataStruct data, BotPathDataManual route)
    {
        var d = data.Door;
        if (!TryDoorway(data.Link, out var frame) || !DoorSwingSpace.LeafFrame(d, out var local, out _))
        {
            return "unknown-geometry";
        }
        var actors = Singleton<GameWorld>.Instance?.AllAlivePlayersList;
        if (actors == null || actors.Count > 256)
        {
            return "unknown-occupancy";
        }
        foreach (var actor in actors)
        {
            if (actor == null || actor == Player)
            {
                continue;
            }
            var diff = PointOf(actor.Position) - frame.Center;
            if (
                Math.Abs(diff.Y) <= 2
                && diff.X * diff.X + diff.Z * diff.Z < DoorOptions.DoorOccupiedRadius * DoorOptions.DoorOccupiedRadius
            )
            {
                return "occupied";
            }
        }
        if (!LeafBlocksRoute(d, route.GetCurrentCorner().Position))
        {
            return "open-leaf-clear";
        }
        local.y = 0;
        var hinge = d.transform.position;
        var tip = hinge + d.GetDoorRotation(d.GetAngle(EDoorState.Shut)) * d.transform.parent.rotation * (local * 2);
        var from = Bot.Position;
        float remaining = 3;
        for (int i = route.CurrentIndex; i < route.PathCorners.Count && remaining > 0; i++)
        {
            var next = route.PathCorners[i].Position;
            var step = Vector3.ClampMagnitude(next - from, remaining);
            if (DoorRouteGeometry.Blocks(from.x, from.z, from.x + step.x, from.z + step.z, hinge.x, hinge.z, tip.x, tip.z))
            {
                return "closed-leaf-blocks-route";
            }
            remaining -= step.magnitude;
            from = next;
        }
        return DoorSwingSpace.SwingClear(d, d.CurrentAngle, d.GetAngle(EDoorState.Shut), Bot, false) ? null : "sweep-occupied";
    }

    private sealed class Observation
    {
        internal DoorDataStruct Data;
        internal BotPathDataManual Path;
        internal object Action;
        internal object Squad;
        internal float StartedPath;
        internal float Started;
        internal float TargetAngle;
        internal EDoorState Target;
        internal int Generation;
        internal bool Own;
        internal DoorStallMonitor Monitor;
        internal WorldInteractiveObject.InteractionState Native;
    }

    private Observation _watch;
    private float _nextDoorSample;

    partial void RecordSuccessfulDoorRequest(DoorDataStruct data, EInteractionType type)
    {
        if (
            !DoorScope
            || type is not (EInteractionType.Open or EInteractionType.Close)
            || !Movable(data.Door)
            || Bot.Mover.ActivePath is not BotPathDataManual path
        )
        {
            return;
        }
        StartDoorWatch(data, path, true, type == EInteractionType.Open ? EDoorState.Open : EDoorState.Shut);
    }

    private void StartDoorWatch(DoorDataStruct data, BotPathDataManual path, bool own, EDoorState target)
    {
        var door = data.Door;
        var native = DoorMotionNetwork.Current(door);
        if (
            native == null
            || native.ResultState is not (EDoorState.Open or EDoorState.Shut)
            || (own && native.ResultState != target)
            || !float.IsFinite(native.ResultAngle)
        )
        {
            return;
        }
        var h = History(door);
        if (h.ConsumedGeneration == h.Generation)
        {
            return;
        }
        _watch = new Observation
        {
            Data = data,
            Path = path,
            Action = Bot.CurrentAction,
            Squad = SquadKey,
            StartedPath = path.TimeStarted,
            Started = Time.time,
            Target = target,
            TargetAngle = native.ResultState == target ? native.ResultAngle : door.CurrentAngle,
            Generation = h.Generation,
            Native = native,
            Own = own,
        };
        _nextDoorSample = Time.time;
        ObserveDoor("C02", door, own ? "started" : "observed-local");
        if (own && target == EDoorState.Shut)
        {
            ObserveDoor("C05", door, "requested");
        }
    }

    partial void TickDoorMaintenance(IBotPathData path, float time)
    {
        var route = path as BotPathDataManual;
        if (route == null || !DoorScope)
        {
            if (_watch != null || _swingDoor != null)
            {
                ResetDoorMaintenance();
            }
            return;
        }
        TickSwing(route, time);
        if (time < _nextDoorSample)
        {
            return;
        }
        if (
            _watch == null
            && (
                !DoorOptions.RecoverFrozenDoors
                || _routeDoor?.Door == null
                || _routeDoor.Door.DoorState != EDoorState.Interacting
                || !IsUsablePath(route)
            )
        )
        {
            return;
        }
        if (!_maintenanceBudget.TryBegin(Time.timeAsDouble, Player.GetInstanceID()))
        {
            return;
        }
        long before = Stopwatch.GetTimestamp();
        try
        {
            _nextDoorSample = time + DoorOptions.DoorSampleInterval;
            if (_watch != null)
            {
                SampleDoor(route, time);
            }
            else if (Movable(_routeDoor.Door))
            {
                StartDoorWatch(new DoorDataStruct(_routeDoor), route, false, DoorMotionNetwork.Current(_routeDoor.Door).ResultState);
            }
        }
        finally
        {
            _maintenanceBudget.Charge(Stopwatch.GetTimestamp() - before);
        }
    }

    private void SampleDoor(BotPathDataManual route, float now)
    {
        var w = _watch;
        var d = w.Data.Door;
        if (
            !Movable(d)
            || !ReferenceEquals(w.Path, route)
            || !ReferenceEquals(Bot.Mover.ActivePath, route)
            || route.TimeStarted != w.StartedPath
            || !ReferenceEquals(w.Action, Bot.CurrentAction)
            || route.CancelRequested
            || route.PausedRequested
            || now < w.Started
            || History(d).Generation != w.Generation
            || !ReferenceEquals(DoorMotionNetwork.Current(d), w.Native)
        )
        {
            _watch = null;
            return;
        }
        bool coherent =
            d.DoorState == w.Target
            && w.Native.ResultState == w.Target
            && !w.Native.IsInProgress
            && Math.Abs(DoorMotion.Delta(d.CurrentAngle, w.TargetAngle)) <= .5;
        bool busy = !coherent && DoorBusy(d, w.Data.Id, w.Own && now - w.Started >= DoorOptions.DoorAnimationGrace);
        bool safe = CanSyncDoor(d) && (!_fikaPresent || w.Own) && History(d).ConsumedGeneration != w.Generation;
        var state = w.Monitor.Sample(
            w.Started,
            now,
            d.CurrentAngle,
            coherent,
            DoorOptions.RecoverFrozenDoors,
            busy,
            safe,
            DoorOptions.DoorSampleInterval,
            DoorOptions.DoorSuspicionDelay,
            DoorOptions.DoorStableDuration,
            DoorOptions.DoorUncertaintyLimit,
            DoorOptions.DoorAnimationGrace
        );
        if (state is DoorObservation.Completed or DoorObservation.Recovered)
        {
            if (w.Own && w.Target == EDoorState.Open)
            {
                History(d).SquadOpens.GetOrCreateValue(w.Squad).Time = now;
            }
            if (w.Own && w.Target == EDoorState.Shut)
            {
                History(d).RetryAfter = 0;
                ObserveDoor("C05", d, "confirmed-shut");
            }
            ObserveDoor("C02", d, state == DoorObservation.Recovered ? "confirmed-recovery" : "native-completed");
            _watch = null;
            return;
        }
        if (state == DoorObservation.Ended)
        {
            ObserveDoor("C02", d, "ended");
            _watch = null;
            return;
        }
        if (state == DoorObservation.Stalled)
        {
            History(d).ConsumedGeneration = w.Generation;
            w.Monitor.MarkRequested();
            if (DoorMotionNetwork.Align(d, w.Target, w.TargetAngle))
            {
                DoorMotionNetwork.Completed(d);
                DoorMotionNetwork.Publish(d);
                ObserveDoor("C02", d, "correction-requested");
            }
        }
        else if (state == DoorObservation.Replan)
        {
            ObserveDoor("C02", d, "replan");
            _watch = null;
            route.Cancel(0);
        }
    }

    partial void ResetDoorMaintenance()
    {
        if (Interacting)
        {
            Clear();
        }
        _watch = null;
        _closeSelection = null;
        _selectedPath = null;
        _selectionAction = null;
        _nextDoorSample = 0;
        _swingDoor = null;
        _stuckObserving = false;
    }
}
