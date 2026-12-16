using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using EFT.Interactive;
using HarmonyLib;
using SAIN.Interop;
using SPT.Reflection.Patching;
using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace SAIN.SAINComponent.Classes.Mover;

public partial class DoorOpener
{
    private Door _swingDoor;
    private WorldInteractiveObject.InteractionState _swingNative;
    private int _swingGeneration;
    private int _swingLinkId;
    private float _swingStart;
    private float _swingFrom;
    private float _swingTo;
    private float _nextPublish;
    private float _nextUnjam;
    private float _stuckSince;
    private bool _unjamming;
    private bool _stuckObserving;
    private Vector3 _stuckAt;

    private bool TryGetMotionLink(Door d, out int id)
    {
        id = -1;
        var links = BotOwner.VoxelesPersonalData.CurVoxel?.DoorLinks;
        if (links == null || links.Count > 48)
        {
            return false;
        }
        foreach (var link in links)
        {
            if (link != null && link.Door == d)
            {
                id = link.Id;
                return true;
            }
        }
        return false;
    }

    private bool TryPushAway(Door d, out float target, out int linkId)
    {
        target = 0;
        linkId = -1;
        if (
            !DoorOptions.CorrectDoorMotion
            || !DoorOptions.DoorPushAway
            || !DoorScope
            || !Movable(d)
            || !CanSyncDoor(d)
            || _swingDoor != null
            || !TryGetMotionLink(d, out linkId)
            || DoorBusy(d, linkId, true)
            || !DoorSwingSpace.LeafFrame(d, out var local, out _)
        )
        {
            return false;
        }
        float shut = d.GetAngle(EDoorState.Shut);
        float open = d.GetAngle(EDoorState.Open);
        if (Math.Abs(DoorMotion.Delta(shut, d.CurrentAngle)) > 5)
        {
            return false;
        }
        var frame = d.GetDoorRotation(shut) * d.transform.parent.rotation * local;
        var swing = d.GetDoorRotation(open) * d.transform.parent.rotation * local;
        var normal = new Vector3(-frame.z, 0, frame.x).normalized;
        if (Vector3.Dot(swing, normal) < 0)
        {
            normal = -normal;
        }
        if (Vector3.Dot(Player.Position - d.transform.position, normal) <= 0)
        {
            return false;
        }
        target = (float)DoorMotion.Away(shut, open);
        if (!_maintenanceBudget.TryBegin(Time.timeAsDouble, Player.GetInstanceID()))
        {
            return false;
        }
        long start = Stopwatch.GetTimestamp();
        try
        {
            if (DoorSwingSpace.SwingClear(d, d.CurrentAngle, target, Bot, false))
            {
                return true;
            }
        }
        finally
        {
            _maintenanceBudget.Charge(Stopwatch.GetTimestamp() - start);
        }
        ObserveDoor("C04", d, "opposite-sweep-occupied");
        return false;
    }

    private void StartSwing(Door door, int linkId, float target, bool unjam)
    {
        _swingDoor = door;
        _swingLinkId = linkId;
        _swingNative = DoorMotionNetwork.Current(door);
        _swingGeneration = History(door).Generation;
        _swingStart = Time.time;
        _swingFrom = door.CurrentAngle;
        _swingTo = target;
        _nextPublish = Time.time;
        _unjamming = unjam;
        ObserveDoor("C04", door, unjam ? "unjam-requested" : "push-away-requested");
    }

    private void TickSwing(BotPathDataManual route, float now)
    {
        if (!DoorOptions.CorrectDoorMotion || !IsUsablePath(route))
        {
            _swingDoor = null;
            _stuckObserving = false;
            return;
        }
        if (_swingDoor != null)
        {
            var d = _swingDoor;
            if (
                !Movable(d)
                || d.DoorState == EDoorState.Shut
                || !CanSyncDoor(d)
                || History(d).Generation != _swingGeneration
                || !ReferenceEquals(_swingNative, DoorMotionNetwork.Current(d))
                || now - _swingStart > 5
                || DoorBusy(d, _swingLinkId, true)
            )
            {
                _swingDoor = null;
                return;
            }
            if (_unjamming)
            {
                if (!_maintenanceBudget.TryBegin(Time.timeAsDouble, Player.GetInstanceID()))
                {
                    return;
                }
                long start = Stopwatch.GetTimestamp();
                try
                {
                    float angle = (float)DoorMotion.At(_swingFrom, _swingTo, now - _swingStart, DoorOptions.DoorSwingDuration);
                    if (
                        !DoorSwingSpace.SwingClear(d, d.CurrentAngle, angle, Bot, true)
                        || !DoorMotionNetwork.Align(d, EDoorState.Open, angle)
                    )
                    {
                        ObserveDoor("C04", d, "unjam-interrupted");
                        _swingDoor = null;
                        return;
                    }
                }
                finally
                {
                    _maintenanceBudget.Charge(Stopwatch.GetTimestamp() - start);
                }
            }
            bool done = Math.Abs(DoorMotion.Delta(d.CurrentAngle, _swingTo)) <= .5;
            if (done || now >= _nextPublish)
            {
                if (_unjamming && done)
                {
                    DoorMotionNetwork.Completed(d);
                }
                DoorMotionNetwork.Publish(d);
                _nextPublish = now + .1f;
                if (done)
                {
                    ObserveDoor("C04", d, _unjamming ? "unjam-confirmed" : "push-away-confirmed");
                    _swingDoor = null;
                }
            }
            return;
        }
        if (!_stuckObserving || Vector3.SqrMagnitude(Bot.Position - _stuckAt) > .04f)
        {
            _stuckObserving = true;
            _stuckAt = Bot.Position;
            _stuckSince = now;
            return;
        }
        if (
            now - _stuckSince < DoorOptions.DoorJamDelay
            || now < _nextUnjam
            || !_maintenanceBudget.TryBegin(Time.timeAsDouble, Player.GetInstanceID())
        )
        {
            return;
        }
        long before = Stopwatch.GetTimestamp();
        try
        {
            _nextUnjam = now + .25f;
            var chest = Bot.Position + Vector3.up;
            var d = DoorSwingSpace.NearestPhysicalLeaf(
                chest,
                chest,
                DoorOptions.DoorLeafDistance,
                static d => d.DoorState == EDoorState.Open,
                out _
            );
            if (
                !Movable(d)
                || !CanSyncDoor(d)
                || !DoorMotion.Reversed(d.GetAngle(EDoorState.Shut), d.GetAngle(EDoorState.Open), d.CurrentAngle)
                || !TryGetMotionLink(d, out int linkId)
                || DoorBusy(d, linkId, false)
            )
            {
                return;
            }
            _nextUnjam = now + 3;
            float target = d.GetAngle(EDoorState.Open);
            if (DoorSwingSpace.SwingClear(d, d.CurrentAngle, target, Bot, true))
            {
                StartSwing(d, linkId, target, true);
            }
            else
            {
                ObserveDoor("C04", d, "unjam-sweep-occupied");
            }
        }
        finally
        {
            _maintenanceBudget.Charge(Stopwatch.GetTimestamp() - before);
        }
    }

    internal readonly struct PushContext
    {
        internal readonly DoorOpener Owner;
        internal readonly Door Door;
        internal readonly int LinkId;
        internal readonly float Target;

        internal PushContext(DoorOpener owner, Door door, int linkId, float target)
        {
            (Owner, Door, LinkId, Target) = (owner, door, linkId, target);
        }

        internal void Started()
        {
            Owner?.StartSwing(Door, LinkId, Target, false);
        }
    }

    internal static PushContext BeforeSmoothOpen(WorldInteractiveObject obj, EDoorState state)
    {
        AdvanceDoorGeneration(obj);
        if (
            state == EDoorState.Open
            && obj is Door door
            && door.InteractingPlayer is Player p
            && SAINEnableClass.GetSAIN(p.ProfileId, out var owner)
            && owner?.DoorOpener is { } opener
            && opener.TryPushAway(door, out float target, out int linkId)
        )
        {
            return new PushContext(opener, door, linkId, target);
        }
        return default;
    }
}

internal sealed class NewDoorInteractionPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(WorldInteractiveObject), "LockForInteraction");
    }

    [PatchPrefix]
    public static void Prefix(WorldInteractiveObject __instance)
    {
        DoorOpener.AdvanceDoorGeneration(__instance);
    }
}

internal sealed class SmoothDoorMotionPatch : ModulePatch
{
    [ThreadStatic]
    internal static Stack<DoorOpener.PushContext> Contexts;

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(WorldInteractiveObject), "InitializeSmoothOpenInteraction");
    }

    [PatchPrefix]
    public static void Prefix(WorldInteractiveObject __instance, EDoorState __0, out bool __state)
    {
        __state = false;
        (Contexts ??= new()).Push(DoorOpener.BeforeSmoothOpen(__instance, __0));
        __state = true;
    }

    [PatchFinalizer]
    public static Exception End(bool __state, Exception __exception)
    {
        if (__state)
        {
            var context = Contexts.Pop();
            if (__exception == null)
            {
                context.Started();
            }
        }
        return __exception;
    }
}

internal sealed class SmoothDoorTargetPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(
            typeof(WorldInteractiveObject.InteractionState),
            "InitSmoothOpen",
            new[] { typeof(EDoorState), typeof(float), typeof(float), typeof(AnimationCurve), typeof(bool) }
        );
    }

    [PatchPrefix]
    public static void Prefix(EDoorState state, ref float resultAngle)
    {
        if (
            state == EDoorState.Open
            && SmoothDoorMotionPatch.Contexts?.Count > 0
            && SmoothDoorMotionPatch.Contexts.Peek() is { Owner: not null } current
        )
        {
            resultAngle = current.Target;
        }
    }
}
