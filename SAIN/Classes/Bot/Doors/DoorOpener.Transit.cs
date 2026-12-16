using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using EFT;
using EFT.Interactive;
using SAIN.Preset.Shared.GlobalSettings.Categories.General;
using UnityEngine;
using RoutePoint = System.Numerics.Vector3;

namespace SAIN.SAINComponent.Classes.Mover;

public partial class DoorOpener
{
    private static readonly DoorTransitBudget _probeBudget = new();
    private readonly List<RoutePoint> _transitRoute = [];
    private readonly List<(NavMeshDoorLink link, Doorway frame)> _transitFrames = [];
    private readonly List<NavMeshDoorLink> _unmeasuredTransitLinks = [];
    private readonly List<DoorDataStruct> _recentTransitRequests = [];
    private NavGraphVoxelSimple _frameVoxel;
    private int _frameLinks;
    private BotPathDataManual _transitPath;
    private object _transitAction;
    private float _transitStarted;
    private float _nextTransitProbe;
    private float _lastTransitProbe;
    private bool _transitValid;
    private bool _directBlocker;
    private NavMeshDoorLink _routeDoor;
    private NavMeshDoorLink _crossingDoor;
    private float _lastDoorOnRoute;
    private Doorway _routeFrame;
    private int _entrySide;
    private DoorTransitProgress _transitProgress;

    public event Action<string, string, float> OnDoorTransit;
    private bool _reportedTransitObserverError;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void RecordTransit(string doorId, string reason, float now)
    {
        var observers = OnDoorTransit;
        if (observers == null)
        {
            return;
        }
        foreach (Action<string, string, float> observer in observers.GetInvocationList())
        {
            try
            {
                observer(doorId, reason, now);
            }
            catch (Exception ex)
            {
                if (!_reportedTransitObserverError)
                {
                    Logger.LogWarning($"Door transit observer failed for {Bot.ProfileId}: {ex.Message}");
                    _reportedTransitObserverError = true;
                }
            }
        }
    }

    internal bool UpdateTransit(BotPathDataManual path, float now)
    {
        var settings = SAINPlugin.LoadedPreset.GlobalSettings.General.Doors;
        if (
            !settings.DoorTransitEnabled
            || !Bot.SAINLayersActive
            || !ReferenceEquals(Bot.Mover.ActivePath, path)
            || !TacticalRoleScope.Supports(Bot)
            || !TacticalIntegration.Allows(Bot)
            || !Player.MovementContext.IsGrounded
        )
        {
            ForgetTransit();
            return false;
        }
        if (path.CancelRequested || path.PausedRequested || !path.Moving)
        {
            _transitValid = false;
            _transitPath = null;
            _crossingDoor = null;
            return false;
        }
        if (
            !ReferenceEquals(path, _transitPath)
            || path.TimeStarted != _transitStarted
            || !ReferenceEquals(Bot.CurrentAction, _transitAction)
        )
        {
            _transitPath = path;
            _transitStarted = path.TimeStarted;
            _transitAction = Bot.CurrentAction;
            _nextTransitProbe = now;
            _transitValid = false;
            _crossingDoor = null;
        }

        if (now < _nextTransitProbe || !_probeBudget.TryBegin(Time.timeAsDouble, Player.GetInstanceID()))
        {
            return false;
        }
        long start = Stopwatch.GetTimestamp();
        try
        {
            _nextTransitProbe = now + .1f;
            _lastTransitProbe = now;
            ProbeDoorway(path, settings, now);
            if (_transitValid && _transitProgress.State == DoorTransitState.Blocked)
            {
                RecordTransit(_routeDoor.Door.Id, "replan", now);
                ForgetTransit();
                return true;
            }
            return false;
        }
        finally
        {
            _probeBudget.Charge(Stopwatch.GetTimestamp() - start);
        }
    }

    private void ForgetTransit()
    {
        _transitPath = null;
        _transitAction = null;
        _transitValid = false;
        _routeDoor = null;
        _crossingDoor = null;
        _transitProgress = default;
    }

    private static RoutePoint PointOf(Vector3 point)
    {
        return new(point.x, point.y, point.z);
    }

    internal static bool TryDoorway(NavMeshDoorLink link, out Doorway frame)
    {
        frame = default;
        if (link == null || link.Door == null)
        {
            return false;
        }
        bool custom = link.name.StartsWith("DoorLink_Custom_", StringComparison.Ordinal);
        // EFT names segments for the interaction they allow. SegmentOpen spans the
        // closed leaf and stays fixed when the door swings. Waypoints uses the same convention.
        var a = link.Open1;
        var b = link.Open2;
        float frameY = (a.y + b.y) * .5f;
        float bottom = link.BottomY;
        if (custom || !(Math.Abs(frameY - bottom) <= .6f))
        {
            float measured = float.PositiveInfinity;
            var panels = link.Door.CollisionColliders;
            if (panels != null && panels.Count <= 16)
            {
                foreach (var panel in panels)
                {
                    if (panel == null || panel.isTrigger || !panel.enabled || !panel.gameObject.activeInHierarchy)
                    {
                        continue;
                    }
                    float floor = panel.bounds.min.y;
                    if (Math.Abs(frameY - floor) <= 4f)
                    {
                        measured = Math.Min(measured, floor);
                    }
                }
            }
            if (!float.IsPositiveInfinity(measured) && (custom || !(Math.Abs(bottom - measured) <= .6f)))
            {
                bottom = measured;
            }
            else if (custom)
            {
                bottom = frameY;
            }
        }
        return Doorway.TryCreate(PointOf(a), PointOf(b), bottom, out frame);
    }

    private void ProbeDoorway(BotPathDataManual path, DoorSettings settings, float now)
    {
        _transitValid = false;
        var position = PointOf(Bot.Position);
        if (now - _lastDoorOnRoute > .5f)
        {
            _crossingDoor = null;
        }
        if (_crossingDoor != null && _crossingDoor.Door != null && _routeFrame.Crossed(position, _entrySide))
        {
            RecordTransit(_crossingDoor.Door.Id, "crossed", now);
            _crossingDoor = null;
            _routeDoor = null;
            _transitProgress = default;
        }

        var voxel = BotOwner.VoxelesPersonalData.CurVoxel;
        var links = voxel?.DoorLinks;
        if (
            links == null
            || links.Count > 48
            || path.PathCorners.Count > 128
            || path.CurrentIndex < 0
            || path.CurrentIndex >= path.PathCorners.Count
        )
        {
            return;
        }

        if (_frameVoxel != voxel || _frameLinks != links.Count)
        {
            _frameVoxel = voxel;
            _frameLinks = links.Count;
            _transitFrames.Clear();
            _unmeasuredTransitLinks.Clear();
            foreach (var link in links)
            {
                if (TryDoorway(link, out var frame))
                {
                    _transitFrames.Add((link, frame));
                }
                else if (link != null && link.Door != null)
                {
                    _unmeasuredTransitLinks.Add(link);
                }
            }
        }
        _transitRoute.Clear();
        _transitRoute.Add(position);
        for (int i = path.CurrentIndex; i < path.PathCorners.Count; i++)
        {
            _transitRoute.Add(PointOf(path.PathCorners[i].Position));
        }

        NavMeshDoorLink selected = null;
        Doorway selectedFrame = default;
        float distance = float.PositiveInfinity;
        foreach (var candidate in _transitFrames)
        {
            var link = candidate.link;
            if (link == null || link.Door == null || !IsDoorOpenable(link.Door))
            {
                continue;
            }
            float routeDistance = candidate.frame.RouteDistance(_transitRoute, settings.DoorTransitAnticipation);
            if (routeDistance < distance)
            {
                selected = link;
                selectedFrame = candidate.frame;
                distance = routeDistance;
            }
        }

        _transitValid = true;
        if (selected == null)
        {
            _transitProgress = default;
            _routeDoor = null;
            return;
        }
        if (_routeDoor != selected)
        {
            _transitProgress = default;
            _routeDoor = selected;
        }
        if (_crossingDoor != selected)
        {
            _routeFrame = selectedFrame;
            _entrySide = Math.Sign(_routeFrame.Side(position));
            _crossingDoor = selected;
        }
        _lastDoorOnRoute = now;
        var door = selected.Door;
        bool interacting = (Interacting && ActiveDoor.Door == door) || (WaitingForSwing && _waitDoor == door);
        bool busy =
            (selected.Opening != null && selected.Opening != BotOwner)
            || door.NoInteractionsAllowed
            || (
                !interacting
                && (
                    door.DoorState == EDoorState.Interacting
                    || BotOwner.DoorOpener.Interacting
                    || Player.MovementContext.CurrentState?.Name == EPlayerState.BreachDoor
                )
            )
            || door.DoorState is not (EDoorState.Shut or EDoorState.Open or EDoorState.Interacting);
        _directBlocker = door.DoorState == EDoorState.Open && LeafBlocksRoute(door, path.GetCurrentCorner().Position);
        var old = _transitProgress.State;
        _transitProgress.Observe(
            now,
            position,
            door.DoorState != EDoorState.Open || _directBlocker,
            busy,
            interacting,
            distance <= settings.DoorTransitSlowDistance,
            settings.DoorTransitBlockedLimit
        );
        if (_transitProgress.State == DoorTransitState.Slowing && old != DoorTransitState.Slowing)
        {
            RecordTransit(door.Id, "slowing", now);
        }
    }

    private bool LeafBlocksRoute(Door door, Vector3 corner)
    {
        var direction = corner - Bot.Position;
        direction.y = 0f;
        float length = direction.magnitude;
        return length > .03f
            && Physics.SphereCast(
                Bot.Position + Vector3.up,
                .2f,
                direction / length,
                out var hit,
                Math.Min(3f, length),
                LayersMaskController.PlayerStaticDoorMask,
                QueryTriggerInteraction.Ignore
            )
            && (hit.collider == door.Collider || (hit.collider != null && hit.collider.GetComponentInParent<Door>() == door));
    }

    private bool TransitAppliesTo(IBotPathData path)
    {
        return _transitValid
            && path != null
            && ReferenceEquals(path, _transitPath)
            && ReferenceEquals(path, Bot.Mover.ActivePath)
            && !_transitPath.CancelRequested
            && !_transitPath.PausedRequested
            && _transitStarted == _transitPath.TimeStarted
            && ReferenceEquals(_transitAction, Bot.CurrentAction)
            && Time.time - _lastTransitProbe <= .35f;
    }

    private bool SuppressDoorSelection(IBotPathData path)
    {
        return TransitAppliesTo(path)
            && (
                (
                    _routeDoor == null
                    && _unmeasuredTransitLinks.Count == 0
                    && !SAINPlugin.LoadedPreset.GlobalSettings.General.Doors.CloseBlockingDoors
                )
                || _transitProgress.State == DoorTransitState.Waiting
            );
    }

    private bool IsUnmeasuredTransitDoor(NavMeshDoorLink link)
    {
        if (
            _unmeasuredTransitLinks.Count == 0
            || link == null
            || _frameVoxel != BotOwner.VoxelesPersonalData.CurVoxel
            || !_unmeasuredTransitLinks.Contains(link)
        )
        {
            return false;
        }
        // A door can have several links. A broken duplicate must not bypass a valid off-route frame.
        foreach (var known in _transitFrames)
        {
            if (known.link != null && known.link.Door == link.Door)
            {
                return false;
            }
        }
        return true;
    }

    internal bool TransitStopsSprint(IBotPathData path)
    {
        return _transitProgress.StopSprint && TransitAppliesTo(path);
    }

    internal float TransitSpeedLimit()
    {
        return StepOutTarget == null && _transitProgress.Slow && TransitAppliesTo(Bot.Mover.ActivePath)
            ? SAINPlugin.LoadedPreset.GlobalSettings.General.Doors.DoorTransitSpeedCap
            : 1f;
    }

    // The native voxel scan rebuilds its candidate structs. Preserve successful commands
    // while their native cooldown runs, including when re-entering a neighboring voxel.
    private void RememberTransitInteraction(DoorDataStruct data, float now)
    {
        if (
            !TransitAppliesTo(Bot.Mover.ActivePath)
            || data.Door == null
            || (data.Door != _routeDoor?.Door && !IsUnmeasuredTransitDoor(data.Link))
        )
        {
            return;
        }
        for (int i = _recentTransitRequests.Count - 1; i >= 0; i--)
        {
            var old = _recentTransitRequests[i];
            if (old.Door == null || old.Door == data.Door || old.CanInteractByTime(now))
            {
                _recentTransitRequests.RemoveAt(i);
            }
        }
        _recentTransitRequests.Add(data);
    }

    private bool SelectTransitDoor(bool selected, ref EInteractionType type, ref DoorDataStruct data, ref int index, float now)
    {
        // Only a native physics hit from RaycastToDoors can admit an unmeasured door.
        // Never synthesize a retry for it or attribute its normal interaction to C01.
        bool nativeOnly = selected && IsUnmeasuredTransitDoor(data.Link);
        // An open panel can obstruct a parallel corridor even when the path
        // never crosses the doorway. C05 rechecks the closed pose and sweep before acting.
        bool obstructingLeaf =
            selected
            && !nativeOnly
            && type == EInteractionType.Close
            && _routeDoor == null
            && SAINPlugin.LoadedPreset.GlobalSettings.General.Doors.CloseBlockingDoors
            && data.Door?.DoorState == EDoorState.Open
            && _transitPath != null
            && LeafBlocksRoute(data.Door, _transitPath.GetCurrentCorner().Position);
        var link = nativeOnly || obstructingLeaf ? data.Link : _routeDoor;
        if (link == null || link.Door == null || (link.Opening != null && link.Opening != BotOwner) || link.Door.NoInteractionsAllowed)
        {
            return false;
        }
        var door = link.Door;
        foreach (var request in _recentTransitRequests)
        {
            if (request.Door == door && !request.CanInteractByTime(now))
            {
                return false;
            }
        }
        if (obstructingLeaf)
        {
            return data.CanInteractByTime(now);
        }
        if (nativeOnly)
        {
            return data.CanInteractByTime(now) && CanInteract(link);
        }
        if (selected && data.Door == door)
        {
            return type != EInteractionType.Close || _directBlocker;
        }
        if (
            !_transitProgress.CanRetry
            || door.DoorState is not (EDoorState.Shut or EDoorState.Open)
            || (door.DoorState == EDoorState.Open && !_directBlocker)
        )
        {
            return false;
        }
        for (int i = 0; i < _interactionDoors.Count && i < 48; i++)
        {
            var candidate = _interactionDoors[i];
            if (candidate.Door != door)
            {
                continue;
            }
            candidate.ManualUpdate(Bot.Position, useTransitRange: true);
            if (!candidate.CanInteractByTime(now) || !candidate.InRangeToInteract(door) || !CanInteract(candidate.Link))
            {
                return false;
            }
            data = candidate;
            index = i;
            type = door.DoorState == EDoorState.Shut ? EInteractionType.Open : EInteractionType.Close;
            RecordTransit(door.Id, "recovery", now);
            return true;
        }
        return false;
    }
}
