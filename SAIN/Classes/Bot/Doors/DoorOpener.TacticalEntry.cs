using System;
using System.Collections.Generic;
using System.Diagnostics;
using EFT;
using EFT.Interactive;
using EFT.InventoryLogic;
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
        internal Vector3 Start, Approach, Exit;
        internal NavMeshPath ToDoor, Through, OwnedPath;
        internal DoorEntryAttempt Attempt;
        internal DoorReservations Board;
        internal DoorReservations.Lease Lease;
        internal bool Prepared;
        internal ECombatDecision Decision;
        internal float RenewAt;
    }

    private Entry _entry;
    private readonly Dictionary<int, float> _entryRetry = new();
    private static readonly DoorTransitBudget EntryProbeBudget = new();
    private float _nextEntryProbe;
    private bool _issuingEntryPath;
    private DoorTacticSettings EntrySettings => SAINPlugin.LoadedPreset.GlobalSettings.General.DoorTactics;
    internal bool HasTacticalEntry => _entry != null;
    internal ECombatDecision TacticalEntryDecision => _entry?.Decision ?? ECombatDecision.None;
    internal bool ProtectEntryPath => HasTacticalEntry && !_issuingEntryPath;

    private bool TrySelectTacticalEntry(DoorDataStruct data, EInteractionType type, IBotPathData path)
    {
        if (HasTacticalEntry) return true;
        if (type != EInteractionType.Open || path == null || Bot.DoorTactic.Active || Time.time < _nextEntryProbe)
            return false;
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

    internal bool TryPreparedEntry(DoorDataStruct data) =>
        !HasTacticalEntry && EntrySettings.EntryPreparedChance > 0 &&
        StartEntry(data, true, null, EntrySettings.EntryPreparedChance);

    private bool EntryAllowed() => SAINPlugin.LoadedPreset.GlobalSettings.General.Doors.NativeDoorEntry &&
        EntrySettings.Enabled && !Bot.IsDead && Bot.SAINLayersActive && TacticalRoleScope.Supports(Bot) &&
        TacticalIntegration.Allows(Bot) && HasBreachContact();

    private static bool CanKick(Door door, Vector3 position) =>
        door != null && door.DoorState == EDoorState.Shut && door.Operatable && door.enabled &&
        door.gameObject.activeInHierarchy && door is not SlidingDoor && !door.IsBroken &&
        door.CanBeBreached && door.CanInteractWithBreach && door.IsBreachAngle(position)
        && door.BreachSuccessRoll(position);

    private bool StartEntry(DoorDataStruct data, bool prepared, Vector3? goal, float chance)
    {
        float time = Time.time;
        _nextEntryProbe = time + .25f;
        if (!EntryAllowed() || Bot.GoalEnemy.KnownPlaces.LastKnownPosition == null || data.Door == null ||
            data.Link == null || Interacting || BotOwner.DoorOpener.Interacting ||
            (_entryRetry.TryGetValue(data.Id, out float retry) && time < retry) ||
            !TryDoorway(data.Link, out var frame) ||
            (goal.HasValue && frame.Side(PointOf(Bot.Position)) * frame.Side(PointOf(goal.Value)) >= 0f))
            return false;
        var door = data.Door;
        if (!EntryProbeBudget.TryBegin(Time.frameCount, Bot.GetInstanceID())) return false;
        long start = Stopwatch.GetTimestamp();
        try
        {
            if (_entryRetry.Count >= 16) _entryRetry.Clear();
            _entryRetry[data.Id] = time + EntrySettings.EntryRetry;
            var source = door.GetBreakInParameters(Bot.Position).InteractionPosition;
            if (ModDetection.ProjectFikaLoaded && door.ForceLocalInteraction || !CanKick(door, source) ||
                Player.Physical.Stamina.NormalValue * 100f < EntrySettings.EntryMinimumStamina ||
                Bot.DoorTactic.DoorReservedByAnother(data.Id))
                return false;
            var entry = new Entry
            {
                Start = Bot.Position, Data = data, Frame = frame, Prepared = prepared,
                Decision = Bot.Decision.CurrentCombatDecision, Attempt = new(time, EntrySettings.EntryCrossingLimit),
            };
            if (!PlanEntry(entry, source) || UnityEngine.Random.value * 100f >= chance ||
                !Bot.DoorTactic.ClaimEntry(data.Id, entry.Attempt.Deadline, prepared, out entry.Board, out entry.Lease))
                return false;
            _entry = entry;
            RecordTransit(door.Id, prepared ? "entry-reservation-inherited" : "entry-reservation-acquired", time);
            RecordTransit(door.Id, entry.Attempt.Result, time);
            if ((Bot.Position - entry.Approach).sqrMagnitude <= .16f || IssueEntryPath(entry, false))
                return true;
            FinishEntry("entry-approach-refused");
            return false;
        }
        finally { EntryProbeBudget.Charge(Stopwatch.GetTimestamp() - start); }
    }

    private bool PlanEntry(Entry entry, Vector3 nativePoint)
    {
        var frame = entry.Frame;
        var center = new Vector3(frame.Center.X, frame.Center.Y, frame.Center.Z);
        var axis = new Vector3(frame.Axis.X, 0f, frame.Axis.Z);
        var normal = Vector3.Cross(Vector3.up, axis) * Mathf.Sign(frame.Side(PointOf(entry.Start)));
        if (!NavMesh.SamplePosition(nativePoint, out var near, .3f, NavMesh.AllAreas) ||
            !NavMesh.SamplePosition(center - normal * 2.5f, out var far, .3f, NavMesh.AllAreas)) return false;
        entry.Approach = near.position;
        entry.Exit = far.position;
        float approachDepth = Vector3.Dot(entry.Approach - center, normal);
        float exitDepth = Vector3.Dot(center - entry.Exit, normal);
        if (Mathf.Abs(frame.Side(PointOf(entry.Start))) <= .15f || approachDepth is < .35f or > 2f ||
            exitDepth is < 1.5f or > 3.5f || Mathf.Abs(entry.Approach.y - entry.Exit.y) > .6f ||
            !DoorPanelClearance.CanStandAt(entry.Data.Door, entry.Exit) ||
            !Bot.Mover.CanGoToPoint(entry.Approach, out entry.ToDoor, true, .1f)) return false;
        entry.Through = new NavMeshPath();
        if (!NavMesh.CalculatePath(entry.Approach, entry.Exit, NavMesh.AllAreas, entry.Through) ||
            entry.Through.status != NavMeshPathStatus.PathComplete) return false;
        var approach = entry.ToDoor.corners;
        var through = entry.Through.corners;
        if (through.Length < 2 || RouteLength(through) > 7f || RouteLength(approach) > 6f) return false;
        foreach (var p in approach)
            if (Vector3.Dot(p - center, normal) < .2f) return false;
        foreach (var p in through)
            if (Mathf.Abs(Vector3.Dot(p - center, axis)) > frame.HalfWidth - .2f || Mathf.Abs(p.y - center.y) > .6f)
                return false;
        return true;
    }

    private static float RouteLength(Vector3[] points)
    {
        float length = 0f;
        for (int i = 1; i < points.Length; i++) length += Vector3.Distance(points[i - 1], points[i]);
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
            if (accepted) entry.OwnedPath = path;
            return accepted;
        }
        finally { _issuingEntryPath = false; }
    }

    public override void ManualUpdate()
    {
        var entry = _entry;
        if (entry == null) return;
        float now = Time.time;
        var attempt = entry.Attempt;
        var door = entry.Data.Door;
        if (!EntryAllowed() || door == null || entry.Prepared && !Bot.DoorTactic.Active)
        { FinishEntry("entry-native-priority"); return; }
        if (!attempt.Tick(now)) { FinishEntry(attempt.Result); return; }
        if (now >= entry.RenewAt)
        {
            if (!entry.Board.Renew(entry.Lease, now, EntrySettings.ReservationDuration))
            { FinishEntry("entry-reservation-expired"); return; }
            entry.RenewAt = now + .5f;
        }
        if (attempt.Phase == DoorEntryAttempt.Stage.Approaching && door.DoorState == EDoorState.Shut &&
            (Bot.Position - entry.Approach).sqrMagnitude <= .16f)
        {
            var data = entry.Data;
            data.ManualUpdate(Bot.Position, true);
            if (!CanKick(door, Bot.Position) || !data.Link.ShallInteract() || !data.InRangeToInteract(door) ||
                !data.CanInteractByTime(now) || Interacting || BotOwner.DoorOpener.Interacting ||
                !attempt.Request(now))
            { FinishEntry("entry-native-request-refused"); return; }
            Bot.Mover.CancelTacticalRoute(entry.ToDoor);
            entry.OwnedPath = null;
            RecordTransit(door.Id, attempt.Result, now);
            if (!InteractWithDoor(ref data, EInteractionType.Breach))
            { FinishEntry("entry-native-request-refused"); return; }
            RememberTransitInteraction(data, now);
        }
        if (door.DoorState == EDoorState.Open)
        {
            var state = Player.MovementContext.CurrentState.Name;
            bool ready = state is not (EPlayerState.BreachDoor or EPlayerState.Approach or EPlayerState.DoorInteraction or EPlayerState.Open)
                && !Interacting && !BotOwner.DoorOpener.Interacting && Player.HandsController?.Item is Weapon
                && Player.HandsController is not IGrenadeController && BotOwner.WeaponManager?.HaveBullets == true;
            var previous = attempt.Phase;
            attempt.Opened(now, ready);
            if (attempt.Phase == DoorEntryAttempt.Stage.Ended) { FinishEntry(attempt.Result); return; }
            if (previous != attempt.Phase && attempt.Phase == DoorEntryAttempt.Stage.Crossing)
            {
                RecordTransit(door.Id, attempt.Result, now);
                if (!DoorPanelClearance.CanStandAt(door, entry.Exit) || !IssueEntryPath(entry, true))
                { FinishEntry("entry-crossing-refused"); return; }
            }
        }
        if (attempt.Phase == DoorEntryAttempt.Stage.Crossing)
        {
            int side = Math.Sign(entry.Frame.Side(PointOf(entry.Start)));
            attempt.Movement(now, side * entry.Frame.Side(PointOf(Bot.Position)) < -.4f, (Bot.Position - entry.Exit).sqrMagnitude <= .25f);
            if (attempt.Phase == DoorEntryAttempt.Stage.Completed) FinishEntry(attempt.Result);
        }
    }

    internal void ObserveTacticalBreach(Door door)
    {
        var entry = _entry;
        if (entry == null || !ReferenceEquals(door, entry.Data.Door) ||
            entry.Attempt.Phase != DoorEntryAttempt.Stage.Interacting || entry.Attempt.OwnBreach) return;
        entry.Attempt.Breached(Time.time);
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
        if (entry == null) return;
        _entry = null;
        Bot.Mover.CancelTacticalRoute(entry.OwnedPath);
        if (!entry.Prepared && entry.Board.Release(entry.Lease))
            RecordTransit(entry.Data.Door?.Id, "entry-reservation-released", Time.time);
        RecordTransit(entry.Data.Door?.Id, reason, Time.time);
        if (entry.Prepared && Bot.DoorTactic.Active) Bot.DoorTactic.End(reason);
    }
}
