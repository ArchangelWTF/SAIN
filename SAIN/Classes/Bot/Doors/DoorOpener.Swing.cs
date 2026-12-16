using Comfort.Common;
using EFT;
using EFT.Interactive;
using UnityEngine;
using UnityEngine.AI;

namespace SAIN.SAINComponent.Classes.Mover;

public partial class DoorOpener
{
    private const float MAX_SWING_TIME = 2.5f;
    private const float SWING_DONE_ANGLE = 1f;
    private const float SWING_WAIT_LIMIT = 3f;
    private const float SWING_WAIT_MEMORY = 1f;
    private const float LEAF_TOUCH_RADIUS = .4f;
    private const float LEAF_TOUCH_DISTANCE = .6f;
    private const float DETOUR_TIME = 2f;
    private const float DETOUR_REACHED = .3f;
    private const float DETOUR_NAVMESH_RANGE = .5f;
    private const float DETOUR_MEMORY = 20f;
    private const int MAX_DETOURS = 2;

    /// <summary>
    ///     Where the bot walks to get clear of a door leaf. Null while it has nothing to avoid or only waits for others to move.
    /// </summary>
    public Vector3? StepOutTarget { get; private set; }

    /// <summary>
    ///     Whether the bot holds off opening a door because someone stands where the leaf swings
    /// </summary>
    public bool WaitingForSwing { get; private set; }

    private Door _waitDoor;
    private float _waitStart;
    private float _waitSeen;

    private Door _detourDoor;
    private object _detourAction;
    private Vector3 _detourTarget;
    private Vector3? _detourNext;
    private float _detourStart;
    private float _detourEnd;
    private int _detours;

    // A room entry or door tactic places the bot itself
    private bool MayMakeRoom
    {
        get
        {
            return SAINPlugin.LoadedPreset.GlobalSettings.General.Doors.StepClearOfDoors
                && !HasTacticalEntry
                && Bot.DoorTactic?.Active != true;
        }
    }

    // The door stays in its interacting state through the hand animation and the whole swing
    private bool IsSwinging(DoorDataStruct data, float time)
    {
        var door = data.Door;
        if (door == null || door.DoorState != EDoorState.Interacting || time > data.LastInteractTime + MAX_SWING_TIME)
        {
            return false;
        }
        float target = door.GetAngle(InteractionType == EInteractionType.Close ? EDoorState.Shut : EDoorState.Open);
        return Mathf.Abs(Mathf.DeltaAngle(door.CurrentAngle, target)) > SWING_DONE_ANGLE;
    }

    private void StayClearOfSwing()
    {
        var door = ActiveDoor.Door;
        if (
            door != null
            && door.DoorState == EDoorState.Interacting
            && MayMakeRoom
            && DoorSwingSpace.TryGetSwing(door, out var swing)
            && swing.Contains(PointOf(Bot.Position))
        )
        {
            StepOutTarget = VectorOf(swing.StepOut(PointOf(Bot.Position)));
        }
    }

    // The game swings a leaf straight through a body, so others get a moment to move. A shut door is opened anyway once that moment is up.
    private bool IsSwingFree(Door door, EInteractionType type, float time)
    {
        if (!MayMakeRoom || !DoorSwingSpace.TryGetSwing(door, out var swing) || !IsSomeoneInSwing(swing))
        {
            return true;
        }
        if (type != EInteractionType.Open)
        {
            return false;
        }
        if (_waitDoor != door || time - _waitSeen > SWING_WAIT_MEMORY)
        {
            _waitDoor = door;
            _waitStart = time;
        }
        _waitSeen = time;
        WaitingForSwing = time - _waitStart < SWING_WAIT_LIMIT;
        return !WaitingForSwing;
    }

    private bool IsSomeoneInSwing(DoorSwing swing)
    {
        var players = Singleton<GameWorld>.Instance?.AllAlivePlayersList;
        if (players == null)
        {
            return false;
        }
        foreach (var player in players)
        {
            if (player != null && player != Player && swing.Contains(PointOf(player.Position)))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    ///     Start walking round the free end of an open leaf that holds the bot up
    /// </summary>
    /// <param name="path">Path the bot is stuck on</param>
    /// <param name="time">Current game time</param>
    /// <returns>True if the bot now walks round the leaf</returns>
    public bool TryWalkRoundLeaf(BotPathDataManual path, float time)
    {
        if (Interacting || !MayMakeRoom)
        {
            return false;
        }
        Vector3 position = Bot.Position;
        Vector3 corner = path.GetCurrentCorner().Position;
        Vector3 direction = corner - position;
        direction.y = 0f;
        Vector3 chest = position + Vector3.up;
        // A sphere cast misses a leaf the bot is already pressed against
        Door door = DoorSwingSpace.NearestPhysicalLeaf(
            chest,
            chest + direction.normalized * LEAF_TOUCH_DISTANCE,
            LEAF_TOUCH_RADIUS,
            static leaf => Movable(leaf) && leaf.DoorState == EDoorState.Open,
            out _
        );
        if (door == null || !DoorSwingSpace.TryGetSwing(door, out var swing))
        {
            return false;
        }
        if (_detourDoor != door || time - _detourStart > DETOUR_MEMORY)
        {
            _detourDoor = door;
            _detours = 0;
        }
        if (_detours >= MAX_DETOURS || !swing.TryPassEnd(PointOf(position), PointOf(corner), out var near, out var far))
        {
            return false;
        }
        if (
            !NavMesh.SamplePosition(VectorOf(near), out var nearHit, DETOUR_NAVMESH_RANGE, NavMesh.AllAreas)
            || !NavMesh.SamplePosition(VectorOf(far), out var farHit, DETOUR_NAVMESH_RANGE, NavMesh.AllAreas)
        )
        {
            return false;
        }
        _detours++;
        _detourStart = time;
        _detourAction = Bot.CurrentAction;
        _detourNext = farHit.position;
        BeginDetourLeg(nearHit.position, time);
        return true;
    }

    internal bool FollowDetour(float time)
    {
        StepOutTarget = null;
        if (time >= _detourEnd)
        {
            return false;
        }
        if (MayMakeRoom && ReferenceEquals(_detourAction, Bot.CurrentAction))
        {
            Vector3 left = _detourTarget - Bot.Position;
            left.y = 0f;
            if (left.sqrMagnitude > DETOUR_REACHED * DETOUR_REACHED)
            {
                StepOutTarget = _detourTarget;
                return true;
            }
            if (_detourNext is Vector3 next)
            {
                _detourNext = null;
                BeginDetourLeg(next, time);
                return true;
            }
        }
        _detourEnd = 0f;
        return false;
    }

    private void BeginDetourLeg(Vector3 target, float time)
    {
        _detourTarget = target;
        _detourEnd = time + DETOUR_TIME;
        StepOutTarget = target;
    }

    private static Vector3 VectorOf(System.Numerics.Vector3 point)
    {
        return new(point.X, point.Y, point.Z);
    }
}
