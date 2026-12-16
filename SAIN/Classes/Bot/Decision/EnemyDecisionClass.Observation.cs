using System;
using SAIN.Layers;
using SAIN.Layers.Combat.Solo;
using SAIN.Layers.Combat.Solo.Cover;
using SAIN.Layers.Combat.Squad;
using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.Classes.Mover;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.Decision;

public partial class EnemyDecisionClass
{
    private readonly CombatPlanProgress _progress = new();
    private Enemy _observationEnemy;
    private string _observationFeature;
    private SAIN.SAINComponent.SubComponents.CoverFinder.CoverPoint _lastReportedCover;
    private Vector3 _lastReportedCoverPosition;
    private int _requestFrame = -1;
    private float _nextProgress;
    private float _arrivalUntil = -1f;
    private bool _yielded;
    private bool _actualObserved;
    private ECombatDecision _confirmedChoice;
    private ESquadDecision _nativeSquad;
    private ESelfActionType _nativeSelf;

    public event Action<string, string, string, string> ActionObserved;
    public event Action<string, string, CombatPlanSample> ProgressObserved;

    internal bool ExecutedAvoidance
    {
        get
        {
            return _observationFeature == "A14-CLIENT"
                && _actualObserved
                && !_yielded
                && TacticalDecisionOwnsMovement
                && _confirmedChoice == Bot.Decision.CurrentCombatDecision;
        }
    }

    public CombatPlanSample CurrentProgress
    {
        get { return _progress.Current; }
    }

    private bool ObservingActions
    {
        get { return ActionObserved != null || SAIN.Components.GameWorldComponent.Instance?.TacticalJournal.Recording == true; }
    }

    private void NotifyAction(string target, string feature, string stage, string action)
    {
        SAIN.Components.GameWorldComponent.Instance?.TacticalJournal.Record(
            Bot,
            "action",
            stage,
            action,
            target: target,
            feature: feature,
            action: action
        );
        var readers = ActionObserved;
        if (readers == null)
        {
            return;
        }
        foreach (Action<string, string, string, string> read in readers.GetInvocationList())
        {
            try
            {
                read(target, feature, stage, action);
            }
            catch (Exception ex)
            {
                Logger.LogWarning("SAIN action observer: " + ex.Message);
            }
        }
    }

    private void NotifyProgress(string target, string feature, CombatPlanSample sample)
    {
        var journal = Bot.DiagnosticJournal;
        if (journal?.Sample(Bot.ProfileId, "action-progress", 1f) == true)
        {
            journal.Detail(Bot, feature, "execution-check", sample, target);
        }
        var readers = ProgressObserved;
        if (readers == null)
        {
            return;
        }
        foreach (Action<string, string, CombatPlanSample> read in readers.GetInvocationList())
        {
            try
            {
                read(target, feature, sample);
            }
            catch (Exception ex)
            {
                Logger.LogWarning("SAIN progress observer: " + ex.Message);
            }
        }
    }

    private void RequestTactic(Enemy enemy, ECombatDecision action, string feature)
    {
        bool changed =
            _yielded || !ReferenceEquals(_observationEnemy, enemy) || _tacticalChoice != action || feature != _observationFeature;
        if (changed)
        {
            EndObservedRequest();
        }
        _tacticalEnemy = _observationEnemy = enemy;
        _tacticalChoice = action;
        _observationFeature = feature;
        _requestFrame = Time.frameCount;
        _yielded = false;
        if (changed)
        {
            _lastReportedCover = null;
            _arrivalUntil = -1f;
            _actualObserved = false;
            _confirmedChoice = ECombatDecision.None;
            if (ObservingActions)
            {
                NotifyAction(enemy.EnemyProfileId, feature, "requested", action.ToString());
            }
        }
    }

    // The native mover recycles a finished path within the same callback. Record the successful
    // physical arrival before it clears the destination and reach distance.
    internal void ObserveTacticalArrival(IBotPathData path)
    {
        if (
            _observationEnemy == null
            || !TacticalDecisionOwnsMovement
            || !Bot.SAINLayersActive
            || _tacticalChoice
                is not (ECombatDecision.RushEnemy or ECombatDecision.Search or ECombatDecision.SeekCover or ECombatDecision.ShiftCover)
        )
        {
            return;
        }
        var position = Bot.Position;
        float reach = Mathf.Max(.25f, path.DestinationReachDistance);
        if ((position - path.Destination).sqrMagnitude > reach * reach)
        {
            return;
        }
        float now = Time.time;
        _arrivalUntil = now + .35f;
        _progress.Observe(now, position.x, position.y, position.z, true, true, false, true, false, "");
        NotifyProgress(_observationEnemy.EnemyProfileId, _observationFeature, _progress.Current);
    }

    internal void ObserveNativeDecision(Enemy enemy, ECombatDecision solo, ESquadDecision squad, ESelfActionType self)
    {
        ApplyProposedTactic();
        if (_observationEnemy == null)
        {
            return;
        }
        bool requested =
            _requestFrame == Time.frameCount
            && ReferenceEquals(_observationEnemy, enemy)
            && squad == ESquadDecision.None
            && self == ESelfActionType.None
            && _tacticalChoice == solo;
        if (requested)
        {
            if (_confirmedChoice != solo)
            {
                _confirmedChoice = solo;
                if (ObservingActions)
                {
                    NotifyAction(enemy.EnemyProfileId, _observationFeature, "accepted", solo.ToString());
                }
            }
        }
        else if (!ReferenceEquals(_observationEnemy, enemy))
        {
            ClearTacticalObservation();
        }
        else if (!_yielded || (!_actualObserved && (_confirmedChoice != solo || _nativeSquad != squad || _nativeSelf != self)))
        {
            bool firstReturn = !_yielded;
            if (firstReturn)
            {
                EndObservedRequest();
            }
            _yielded = true;
            _tacticalEnemy = null;
            _confirmedChoice = solo;
            _actualObserved = false;
            _nativeSquad = squad;
            _nativeSelf = self;
            string target = _observationEnemy.EnemyProfileId;
            if (firstReturn)
            {
                NotifyAction(target, "A13", "returned", _observationFeature);
            }
            if (ObservingActions)
            {
                NotifyAction(target, "A13", "native-decision", solo.ToString());
            }
        }
    }

    internal void ObserveStartedAction(IBotAction action)
    {
        if (
            _actualObserved
            || _observationEnemy == null
            || !ReferenceEquals(_observationEnemy, Bot.GoalEnemy)
            || Bot.Decision.CurrentCombatDecision != _confirmedChoice
        )
        {
            return;
        }
        bool matches = Bot.ActiveLayer switch
        {
            ESAINLayer.Squad when _yielded && _nativeSelf == ESelfActionType.None && _nativeSquad == Bot.Decision.CurrentSquadDecision =>
                _nativeSquad switch
                {
                    ESquadDecision.Regroup => action is RegroupAction,
                    ESquadDecision.Suppress => action is SuppressAction,
                    ESquadDecision.Help or ESquadDecision.Search => action is SearchAction,
                    ESquadDecision.GroupSearch => Bot.Squad.IAmLeader ? action is SearchAction : action is FollowSearchParty,
                    ESquadDecision.PushSuppressedEnemy => action is RushEnemyAction,
                    _ => false,
                },
            ESAINLayer.Combat when _yielded && _nativeSelf == ESelfActionType.Surgery && action is DoSurgeryAction => true,
            ESAINLayer.Combat => _confirmedChoice switch
            {
                ECombatDecision.StandAndShoot or ECombatDecision.ShootDistantEnemy => action is StandAndShootAction,
                ECombatDecision.MoveToEngage => action is MoveToEngageAction,
                ECombatDecision.Search => action is SearchAction,
                ECombatDecision.RushEnemy => action is RushEnemyAction,
                ECombatDecision.ShiftCover => action is ShiftCoverAction,
                ECombatDecision.SeekCover or ECombatDecision.Retreat => action is SeekCoverAction,
                ECombatDecision.Freeze => action is FreezeAction,
                ECombatDecision.ThrowGrenade => action is ThrowGrenadeAction,
                ECombatDecision.DoorTactic => action is DoorTacticAction,
                ECombatDecision.MeleeAttack => action is MeleeAttackAction,
                ECombatDecision.FightZombies => action is FightZombiesAction,
                _ => false,
            },
            _ => false,
        };
        if (!matches)
        {
            return;
        }
        _actualObserved = true;
        NotifyAction(_observationEnemy.EnemyProfileId, _yielded ? "A13" : _observationFeature, "started", action.Name);
    }

    public override void ManualUpdate()
    {
        base.ManualUpdate();
        var enemy = _observationEnemy;
        if (enemy == null || Time.time < _nextProgress)
        {
            return;
        }
        if (!ReferenceEquals(enemy, Bot.GoalEnemy))
        {
            ClearTacticalObservation();
            return;
        }
        _nextProgress = Time.time + .1f;
        bool owned = TacticalDecisionOwnsMovement && Bot.SAINLayersActive;
        ObserveNativeCover(owned, enemy);
        bool productive =
            BotOwner.ShootData.Shooting
            && Bot.Decision.CurrentSelfDecision == ESelfActionType.None
            && !BotOwner.WeaponManager.Reload.Reloading
            && !BotOwner.WeaponManager.Selector.IsChanging;
        var path = Bot.Mover.ActivePath;
        string pause =
            Bot.Decision.CurrentSelfDecision != ESelfActionType.None || Bot.Decision.CurrentSquadDecision != ESquadDecision.None
                ? "native-priority"
            : Bot.Grenade.GrenadeDangerPoint != null ? "grenade-escape"
            : BotOwner.DoorOpener.Interacting || path?.Status == EBotMoveStatus.DoorInteraction ? "door"
            : BotOwner.WeaponManager.Reload.Reloading
            || BotOwner.WeaponManager.Selector.IsChanging
            || BotOwner.WeaponManager.Grenades.ThrowindNow
                ? "hands"
            : path?.Status == EBotMoveStatus.Paused
            || (_tacticalChoice == ECombatDecision.Search && Bot.Search.CurrentState == ESearchMove.Wait)
                ? "path"
            : productive || Bot.ManualShoot.Shooting ? "shooting"
            : "";
        bool moving =
            _tacticalChoice
            is ECombatDecision.RushEnemy
                or ECombatDecision.Search
                or ECombatDecision.SeekCover
                or ECombatDecision.ShiftCover;
        bool confirmedCover =
            _tacticalChoice is ECombatDecision.SeekCover or ECombatDecision.ShiftCover
            && Bot.Cover.CoverInUse is { BotInThisCover: true } used
            && (used.Position - Bot.Position).sqrMagnitude <= 2.25f;
        bool arrived =
            owned
            && moving
            && (
                Time.time <= _arrivalUntil
                || confirmedCover
                || (_tacticalChoice == ECombatDecision.Search && enemy.KnownPlaces.LastKnownPlace?.HasArrivedPersonal == true)
            );
        var pos = Bot.Position;
        _progress.Observe(
            Time.time,
            pos.x,
            pos.y,
            pos.z,
            owned,
            moving,
            _tacticalChoice == ECombatDecision.Freeze || _observationFeature == "A03",
            arrived,
            productive,
            pause
        );
        NotifyProgress(enemy.EnemyProfileId, _observationFeature, _progress.Current);
    }

    private void ObserveNativeCover(bool owned, Enemy enemy)
    {
        if (
            !owned
            || !_actualObserved
            || _observationFeature is not ("A01" or "A02")
            || _confirmedChoice is not (ECombatDecision.SeekCover or ECombatDecision.Retreat or ECombatDecision.ShiftCover)
        )
        {
            _lastReportedCover = null;
            return;
        }
        var journal = SAIN.Components.GameWorldComponent.Instance?.TacticalJournal;
        if (journal?.Recording != true)
        {
            return;
        }
        var cover = Bot.Cover.CoverPoint_MovingTo ?? Bot.Cover.CoverInUse;
        if (cover == null || cover.CoverData.IsBad)
        {
            _lastReportedCover = null;
            return;
        }
        var position = cover.Position;
        if (ReferenceEquals(_lastReportedCover, cover) && (position - _lastReportedCoverPosition).sqrMagnitude < .01f)
        {
            return;
        }
        _lastReportedCover = cover;
        _lastReportedCoverPosition = position;
        journal.Record(
            Bot,
            "cover",
            "selected",
            System.FormattableString.Invariant($"{position.x:R},{position.y:R},{position.z:R}"),
            target: enemy.EnemyProfileId,
            feature: _observationFeature
        );
    }

    private void EndObservedRequest()
    {
        if (_yielded || _observationEnemy == null || !ObservingActions)
        {
            return;
        }
        NotifyAction(
            _observationEnemy.EnemyProfileId,
            _observationFeature,
            _confirmedChoice == ECombatDecision.None ? "rejected" : "released",
            _tacticalChoice.ToString()
        );
    }

    private void ClearTacticalObservation()
    {
        EndObservedRequest();
        _tacticalEnemy = null;
        _observationEnemy = null;
        _observationFeature = null;
        _lastReportedCover = null;
        _requestFrame = -1;
        _arrivalUntil = -1f;
        _yielded = _actualObserved = false;
        _confirmedChoice = ECombatDecision.None;
        _progress.Reset();
    }
}
