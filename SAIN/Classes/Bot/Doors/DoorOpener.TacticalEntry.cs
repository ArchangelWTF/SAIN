using System;
using System.Collections.Generic;
using System.Diagnostics;
using EFT;
using EFT.Interactive;
using EFT.InventoryLogic;
using SAIN.Layers;
using SAIN.Layers.Combat.Solo;
using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.GlobalSettings.Categories.General;
using SAIN.SAINComponent.Classes.Tactics;
using UnityEngine;
using UnityEngine.AI;

namespace SAIN.SAINComponent.Classes.Mover;

public partial class DoorOpener
{
    private sealed class Entry
    {
        internal DoorDataStruct Data;
        internal Doorway Frame;
        internal Vector3 Start;
        internal Vector3 Approach;
        internal Vector3 Exit;
        internal NavMeshPath ToDoor;
        internal NavMeshPath Through;
        internal NavMeshPath OwnedPath;
        internal Vector3[] ApproachCorners;
        internal Vector3[] ThroughCorners;
        internal IBotPathData OwnedMove;
        internal DoorEntryAttempt Attempt;
        internal DoorReservations Board;
        internal DoorReservations.Lease Lease;
        internal bool Prepared;
        internal IBotAction Action;
        internal ESAINLayer Layer;
        internal ECombatDecision Decision;
        internal float RenewAt;
        internal float NextClearance;
    }

    private Entry _entry;
    private readonly Dictionary<int, float> _entryRetry = new();
    private static readonly DoorTransitBudget _entryProbeBudget = new();
    private float _nextEntryProbe;
    private bool _issuingEntryPath;

    private DoorTacticSettings EntrySettings
    {
        get { return SAINPlugin.LoadedPreset.GlobalSettings.General.DoorTactics; }
    }

    internal bool HasTacticalEntry
    {
        get { return _entry != null; }
    }

    internal object TacticalEntryOwner
    {
        get { return _entry; }
    }

    internal ECombatDecision TacticalEntryDecision
    {
        get { return _entry?.Decision ?? ECombatDecision.None; }
    }

    internal bool EntryBreachObserved
    {
        get { return _entry?.Attempt.OwnBreach == true; }
    }

    internal DoorEntryAttempt.Stage? ActiveEntryPhase
    {
        get
        {
            return
                _entry is { Action: not null } entry
                && entry.Data.Door != null
                && ReferenceEquals(entry.Action, Bot.CurrentAction)
                && Bot.ActiveLayer == entry.Layer
                && Bot.Decision.CurrentCombatDecision == entry.Decision
                && HasBreachContact()
                && (!entry.Prepared || entry.Action is DoorTacticAction action && action.IsExecuting(Bot.DoorTactic.LiveSession))
                ? entry.Attempt.ExecutionAt(Time.time)
                : null;
        }
    }

    internal bool ProtectEntryPath
    {
        get { return HasTacticalEntry && !_issuingEntryPath; }
    }

    internal bool OwnsEntryRoute(NavMeshPath route)
    {
        return route != null
            && _entry != null
            && (
                _entry.Attempt.Phase == DoorEntryAttempt.Stage.Approaching && ReferenceEquals(_entry.ToDoor, route)
                || _entry.Attempt.Phase == DoorEntryAttempt.Stage.Crossing && ReferenceEquals(_entry.Through, route)
            );
    }

    private bool TrySelectTacticalEntry(DoorDataStruct data, EInteractionType type, IBotPathData path)
    {
        if (HasTacticalEntry)
        {
            return true;
        }
        if (type != EInteractionType.Open || path == null || Bot.DoorTactic.Active || Time.time < _nextEntryProbe)
        {
            return false;
        }
        var decision = Bot.Decision.CurrentCombatDecision;
        var settings = EntrySettings;
        float chance = decision switch
        {
            ECombatDecision.RushEnemy => settings.EntryRushChance,
            ECombatDecision.Retreat or ECombatDecision.RunAway => settings.EntryRetreatChance,
            ECombatDecision.Search => Bot.GoalEnemy?.IsVisible == false ? settings.EntrySearchChance : 0f,
            ECombatDecision.MoveToEngage or ECombatDecision.SeekCover or ECombatDecision.ShiftCover => settings.EntryMoveChance,
            _ => 0f,
        };
        return chance > 0 && StartEntry(data, false, path.Destination, chance);
    }

    internal bool TryPreparedEntry(DoorDataStruct data)
    {
        return !HasTacticalEntry
            && EntrySettings.EntryPreparedChance > 0
            && StartEntry(data, true, null, EntrySettings.EntryPreparedChance);
    }

    private bool EntryAllowed()
    {
        return SAINPlugin.LoadedPreset.GlobalSettings.General.Doors.NativeDoorEntry
            && EntrySettings.Enabled
            && !Bot.IsDead
            && Bot.SAINLayersActive
            && TacticalRoleScope.Supports(Bot)
            && TacticalIntegration.Allows(Bot)
            && HasBreachContact();
    }

    private static bool CanKick(Door door, Vector3 position)
    {
        return door != null
            && door.DoorState == EDoorState.Shut
            && door.Operatable
            && door.enabled
            && door.gameObject.activeInHierarchy
            && door is not SlidingDoor
            && !door.IsBroken
            && door.CanBeBreached
            && door.CanInteractWithBreach
            && door.IsBreachAngle(position)
            && door.BreachSuccessRoll(position);
    }

    private bool StartEntry(DoorDataStruct data, bool prepared, Vector3? goal, float chance)
    {
        float time = Time.time;
        _nextEntryProbe = time + .25f;
        if (
            !EntryAllowed()
            || Bot.GoalEnemy.KnownPlaces.LastKnownPosition == null
            || data.Door == null
            || data.Link == null
            || Interacting
            || BotOwner.DoorOpener.Interacting
            || InNativeDoorAnimation()
            || (_entryRetry.TryGetValue(data.Id, out float retry) && time < retry)
            || !TryDoorway(data.Link, out var frame)
            || (goal.HasValue && frame.Side(PointOf(Bot.Position)) * frame.Side(PointOf(goal.Value)) >= 0f)
        )
        {
            return false;
        }
        var door = data.Door;
        if (!_entryProbeBudget.TryBegin(Time.timeAsDouble, Bot.GetInstanceID()))
        {
            return false;
        }
        long start = Stopwatch.GetTimestamp();
        try
        {
            if (_entryRetry.Count >= 32)
            {
                _entryRetry.Clear();
            }
            _entryRetry[data.Id] = time + EntrySettings.EntryRetry;
            var source = door.GetBreakInParameters(Bot.Position).InteractionPosition;
            float stamina = Player.Physical.Stamina.NormalValue * 100f;
            if (
                ModDetection.ProjectFikaLoaded && door.ForceLocalInteraction
                || !CanKick(door, source)
                || !float.IsFinite(stamina)
                || stamina < EntrySettings.EntryMinimumStamina
                || Bot.DoorTactic.DoorReservedByAnother(data.Id)
            )
            {
                return false;
            }
            var entry = new Entry
            {
                Start = Bot.Position,
                Data = data,
                Frame = frame,
                Prepared = prepared,
                Action = Bot.CurrentAction,
                Layer = Bot.ActiveLayer,
                Decision = Bot.Decision.CurrentCombatDecision,
                Attempt = new(time, EntrySettings.EntryCrossingLimit),
            };
            string refusal = PlanEntry(entry, source);
            if (refusal != null)
            {
                RecordTransit(door.Id, refusal, time);
                return false;
            }
            if (
                UnityEngine.Random.value * 100f >= chance
                || !Bot.DoorTactic.ClaimEntry(data.Id, entry.Attempt.Deadline, prepared, out entry.Board, out entry.Lease)
            )
            {
                return false;
            }
            _entry = entry;
            if (!prepared)
            {
                Bot.DoorTactic.OfferEntrySupport(data, entry);
            }
            if (entry.Lease != null)
            {
                RecordTransit(door.Id, prepared ? "entry-reservation-inherited" : "entry-reservation-acquired", time);
            }
            RecordTransit(door.Id, entry.Attempt.Result, time);
            if ((Bot.Position - entry.Approach).sqrMagnitude <= .16f || IssueEntryPath(entry, false))
            {
                entry.Attempt.ConfirmExecution(DoorEntryAttempt.Stage.Approaching);
                return true;
            }
            FinishEntry("entry-approach-refused");
            return false;
        }
        finally
        {
            _entryProbeBudget.Charge(Stopwatch.GetTimestamp() - start);
        }
    }

    private string PlanEntry(Entry entry, Vector3 nativePoint)
    {
        var frame = entry.Frame;
        var center = new Vector3(frame.Center.X, frame.Center.Y, frame.Center.Z);
        var axis = new Vector3(frame.Axis.X, 0f, frame.Axis.Z);
        var normal = Vector3.Cross(Vector3.up, axis) * Mathf.Sign(frame.Side(PointOf(entry.Start)));
        if (
            !NavMesh.SamplePosition(nativePoint, out var near, .3f, NavMesh.AllAreas)
            || !NavMesh.SamplePosition(center - normal * 2.5f, out var far, .3f, NavMesh.AllAreas)
        )
        {
            return "entry-no-navmesh-lane";
        }
        entry.Approach = near.position;
        entry.Exit = far.position;
        float approachDepth = Vector3.Dot(entry.Approach - center, normal);
        float exitDepth = Vector3.Dot(center - entry.Exit, normal);
        if (
            !DoorEntryAttempt.ValidLane(
                frame.HalfWidth,
                frame.Side(PointOf(entry.Start)),
                approachDepth,
                exitDepth,
                Vector3.Dot(entry.Approach - center, axis),
                Vector3.Dot(entry.Exit - center, axis),
                entry.Approach.y - entry.Exit.y
            )
        )
        {
            return "entry-bad-alignment";
        }
        if (!DoorPanelClearance.CanStandAt(entry.Data.Door, entry.Exit))
        {
            return "entry-exit-blocked";
        }
        if (!Bot.Mover.CanGoToPoint(entry.Approach, out entry.ToDoor, true, .1f))
        {
            return "entry-no-approach-route";
        }
        entry.Through = new NavMeshPath();
        if (
            !NavMesh.CalculatePath(entry.Approach, entry.Exit, NavMesh.AllAreas, entry.Through)
            || entry.Through.status != NavMeshPathStatus.PathComplete
        )
        {
            return "entry-no-through-route";
        }
        var approach = entry.ApproachCorners = entry.ToDoor.corners;
        var through = entry.ThroughCorners = entry.Through.corners;
        if (through.Length < 2 || through.Length > 64 || RouteLength(through) > 7f)
        {
            return "entry-no-through-route";
        }
        if (approach.Length > 64 || RouteLength(approach) > 6f)
        {
            return "entry-no-approach-route";
        }
        foreach (var p in approach)
        {
            if (Vector3.Dot(p - center, normal) < .2f)
            {
                return "entry-approach-crosses-door";
            }
        }
        foreach (var p in through)
        {
            if (Mathf.Abs(Vector3.Dot(p - center, axis)) > frame.HalfWidth - .2f || Mathf.Abs(p.y - center.y) > .6f)
            {
                return "entry-route-leaves-door-corridor";
            }
        }
        entry.NextClearance = Time.time + .2f;
        return CheckEntryGeometry(entry);
    }

    private bool InNativeDoorAnimation()
    {
        return Player.MovementContext.CurrentState.Name
            is EPlayerState.BreachDoor
                or EPlayerState.Approach
                or EPlayerState.DoorInteraction
                or EPlayerState.Open;
    }

    private string CheckEntryGeometry(Entry entry)
    {
        var door = entry.Data.Door;
        if (door == null || !TryDoorway(entry.Data.Link, out var current) || (current.Center - entry.Frame.Center).LengthSquared() > .01f)
        {
            return "entry-door-frame-changed";
        }
        if (door.DoorState is not (EDoorState.Shut or EDoorState.Open or EDoorState.Breaching or EDoorState.Interacting))
        {
            return "entry-door-unavailable";
        }
        return DoorEntryClearance.Check(Player, door, entry.Frame, entry.ApproachCorners, entry.ThroughCorners);
    }

    private static float RouteLength(Vector3[] points)
    {
        float length = 0f;
        for (int i = 1; i < points.Length; i++)
        {
            length += Vector3.Distance(points[i - 1], points[i]);
        }
        return length;
    }

    private bool IssueEntryPath(Entry entry, bool crossing)
    {
        _issuingEntryPath = true;
        try
        {
            var path = crossing ? entry.Through : entry.ToDoor;
            bool accepted = crossing
                ? Bot.Mover.RunToPointByWay(path, true, .35f, ESprintUrgency.High, false)
                : Bot.Mover.WalkToPointByWay(path, true, .25f, false);
            if (accepted)
            {
                entry.OwnedPath = path;
                entry.OwnedMove = Bot.Mover.FindTacticalRoute(path);
            }
            return accepted;
        }
        finally
        {
            _issuingEntryPath = false;
        }
    }

    public override void ManualUpdate()
    {
        var entry = _entry;
        if (entry == null)
        {
            return;
        }
        float now = Time.time;
        var attempt = entry.Attempt;
        var door = entry.Data.Door;
        if (!EntryAllowed() || door == null || entry.Prepared && !Bot.DoorTactic.Active)
        {
            FinishEntry("entry-native-priority");
            return;
        }
        if (!attempt.Tick(now))
        {
            FinishEntry(attempt.Result);
            return;
        }
        bool crossing = attempt.Phase == DoorEntryAttempt.Stage.Crossing;
        if (
            attempt.Phase != DoorEntryAttempt.Stage.Interacting
            && (Bot.Position - (crossing ? entry.Exit : entry.Approach)).sqrMagnitude > (crossing ? .25f : .16f)
            && (entry.OwnedMove == null || !ReferenceEquals(Bot.Mover.FindTacticalRoute(entry.OwnedPath), entry.OwnedMove))
            && !(Bot.Mover.ActivePath == null && entry.OwnedMove?.Status == EBotMoveStatus.Complete)
        )
        {
            FinishEntry("entry-route-replaced");
            return;
        }
        if (entry.Lease != null && now >= entry.RenewAt)
        {
            if (!Bot.DoorTactic.RenewReservation(entry.Board, entry.Lease, now))
            {
                FinishEntry("entry-reservation-expired");
                return;
            }
            entry.RenewAt = now + Bot.DoorTactic.ReservationRenewInterval;
        }
        if (now >= entry.NextClearance)
        {
            if (!_entryProbeBudget.TryBegin(Time.timeAsDouble, Bot.GetInstanceID()))
            {
                return;
            }
            long start = Stopwatch.GetTimestamp();
            try
            {
                entry.NextClearance = now + .2f;
                string problem = CheckEntryGeometry(entry);
                if (problem != null)
                {
                    FinishEntry(problem);
                    return;
                }
            }
            finally
            {
                _entryProbeBudget.Charge(Stopwatch.GetTimestamp() - start);
            }
        }
        if (
            attempt.Phase == DoorEntryAttempt.Stage.Approaching
            && door.DoorState == EDoorState.Shut
            && (Bot.Position - entry.Approach).sqrMagnitude <= .16f
        )
        {
            var data = entry.Data;
            data.ManualUpdate(Bot.Position, true);
            if (
                !float.IsFinite(Player.Physical.Stamina.NormalValue)
                || !CanKick(door, Bot.Position)
                || InNativeDoorAnimation()
                || !data.Link.ShallInteract()
                || !data.InRangeToInteract(door)
                || !data.CanInteractByTime(now)
                || Interacting
                || BotOwner.DoorOpener.Interacting
                || !attempt.Request(now)
            )
            {
                FinishEntry("entry-native-request-refused");
                return;
            }
            Bot.Mover.CancelTacticalRoute(entry.ToDoor);
            entry.OwnedPath = null;
            entry.OwnedMove = null;
            RecordTransit(door.Id, attempt.Result, now);
            if (!InteractWithDoor(ref data, EInteractionType.Breach))
            {
                FinishEntry("entry-native-request-refused");
                return;
            }
            attempt.ConfirmExecution(DoorEntryAttempt.Stage.Interacting);
            RememberTransitInteraction(data, now);
        }
        if (door.DoorState == EDoorState.Open)
        {
            var state = Player.MovementContext.CurrentState.Name;
            bool ready =
                state is not (EPlayerState.BreachDoor or EPlayerState.Approach or EPlayerState.DoorInteraction or EPlayerState.Open)
                && !Interacting
                && !BotOwner.DoorOpener.Interacting
                && Player.HandsController?.Item is Weapon
                && Player.HandsController is not IGrenadeController
                && BotOwner.WeaponManager?.HaveBullets == true;
            var previous = attempt.Phase;
            attempt.Opened(now, ready);
            if (attempt.Phase == DoorEntryAttempt.Stage.Ended)
            {
                FinishEntry(attempt.Result);
                return;
            }
            if (previous != attempt.Phase && attempt.Phase == DoorEntryAttempt.Stage.Crossing)
            {
                RecordTransit(door.Id, attempt.Result, now);
                if (!DoorPanelClearance.CanStandAt(door, entry.Exit) || !IssueEntryPath(entry, true))
                {
                    FinishEntry("entry-crossing-refused");
                    return;
                }
                attempt.ConfirmExecution(DoorEntryAttempt.Stage.Crossing);
            }
        }
        if (attempt.Phase == DoorEntryAttempt.Stage.Crossing)
        {
            int side = Math.Sign(entry.Frame.Side(PointOf(entry.Start)));
            attempt.Movement(now, side * entry.Frame.Side(PointOf(Bot.Position)) < -.4f, (Bot.Position - entry.Exit).sqrMagnitude <= .25f);
            if (attempt.Phase == DoorEntryAttempt.Stage.Completed)
            {
                Bot.OnTacticalManeuver("D15", "entry crossed");
                FinishEntry(attempt.Result);
                return;
            }
        }
        if (attempt.Phase != DoorEntryAttempt.Stage.Interacting)
        {
            Bot.Steering.LookToPoint(entry.Exit + Vector3.up * 1.2f);
        }
    }

    internal void ObserveTacticalBreach(Door door)
    {
        var entry = _entry;
        if (
            entry == null
            || !ReferenceEquals(door, entry.Data.Door)
            || entry.Attempt.Phase != DoorEntryAttempt.Stage.Interacting
            || entry.Attempt.OwnBreach
        )
        {
            return;
        }
        entry.Attempt.Breached(Time.time);
        Bot.OnTacticalManeuver("D15", "breach observed");
        RecordTransit(door.Id, entry.Attempt.Result, Time.time);
    }

    internal void ResetEntryOwnership()
    {
        FinishEntry("entry-ownership-released");
        _entryRetry.Clear();
        _nextEntryProbe = 0f;
    }

    private void FinishEntry(string reason)
    {
        var entry = _entry;
        if (entry == null)
        {
            return;
        }
        _entry = null;
        if (reason == "entry-approach-timeout")
        {
            // Distinguish slow progress, a stopped route and vertical separation
            // without turning an expired reservation into a successful crossing.
            Bot.DiagnosticJournal?.Detail(
                Bot,
                "C01",
                "entry-distance-at-timeout",
                new
                {
                    door = entry.Data.Door?.Id,
                    startDistance = Vector3.Distance(entry.Start, entry.Approach),
                    remaining = Vector3.Distance(Bot.Position, entry.Approach),
                    vertical = Bot.Position.y - entry.Approach.y,
                    route = entry.OwnedMove?.Status.ToString(),
                    moving = entry.OwnedMove?.Moving == true,
                }
            );
        }
        Bot.Mover.CancelTacticalRoute(entry.OwnedPath);
        if (!entry.Prepared && entry.Board?.Release(entry.Lease) == true)
        {
            RecordTransit(entry.Data.Door?.Id, "entry-reservation-released", Time.time);
        }
        RecordTransit(entry.Data.Door?.Id, reason, Time.time);
        if (entry.Prepared && Bot.DoorTactic.Active)
        {
            Bot.DoorTactic.End(reason);
        }
    }
}
