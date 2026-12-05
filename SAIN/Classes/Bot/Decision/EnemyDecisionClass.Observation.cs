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
    private readonly CombatPlanProgress progress = new();
    private Enemy observationEnemy;
    private string observationFeature;
    private int requestFrame = -1;
    private float nextProgress;
    private float arrivalUntil = -1f;
    private bool yielded, actualObserved;
    private ECombatDecision confirmedChoice;
    private ESquadDecision nativeSquad;
    private ESelfActionType nativeSelf;

    public event Action<string, string, string, string> ActionObserved;
    public event Action<string, string, CombatPlanSample> ProgressObserved;
    internal bool ExecutedAvoidance => observationFeature == "A14-CLIENT" && actualObserved && !yielded &&
        TacticalDecisionOwnsMovement && confirmedChoice == Bot.Decision.CurrentCombatDecision;
    public CombatPlanSample CurrentProgress => progress.Current;

    private void RequestTactic(Enemy enemy, ECombatDecision action, string feature)
    {
        bool changed = yielded || !ReferenceEquals(observationEnemy, enemy) || confirmedChoice != action || feature != observationFeature;
        tacticalEnemy = observationEnemy = enemy;
        tacticalChoice = action;
        observationFeature = feature;
        requestFrame = Time.frameCount;
        yielded = false;
        if (changed)
        {
            arrivalUntil = -1f;
            actualObserved = false;
            confirmedChoice = ECombatDecision.None;
            ActionObserved?.Invoke(enemy.EnemyProfileId, feature, "requested", action.ToString());
        }
    }

    // The native mover recycles a finished path within the same callback. Record the successful
    // physical arrival before it clears the destination and reach distance.
    internal void ObserveTacticalArrival(IBotPathData path)
    {
        if (observationEnemy == null || !TacticalDecisionOwnsMovement || !Bot.SAINLayersActive ||
            tacticalChoice is not (ECombatDecision.RushEnemy or ECombatDecision.Search or ECombatDecision.SeekCover or ECombatDecision.ShiftCover)) return;
        var position = Bot.Position;
        float reach = Mathf.Max(.25f, path.DestinationReachDistance);
        if ((position - path.Destination).sqrMagnitude > reach * reach) return;
        float now = Time.time;
        arrivalUntil = now + .35f;
        progress.Observe(now, position.x, position.y, position.z, true, true, false, true, false, "");
        ProgressObserved?.Invoke(observationEnemy.EnemyProfileId, observationFeature, progress.Current);
    }

    internal void ObserveNativeDecision(Enemy enemy, ECombatDecision solo, ESquadDecision squad, ESelfActionType self)
    {
        if (observationEnemy == null) return;
        bool requested = requestFrame == Time.frameCount && ReferenceEquals(observationEnemy, enemy)
            && squad == ESquadDecision.None && self == ESelfActionType.None && tacticalChoice == solo;
        if (requested)
        {
            if (confirmedChoice != solo)
            {
                confirmedChoice = solo;
                ActionObserved?.Invoke(enemy.EnemyProfileId, observationFeature, "accepted", solo.ToString());
            }
        }
        else if (!ReferenceEquals(observationEnemy, enemy))
        {
            ClearTacticalObservation();
        }
        else if (!yielded || (!actualObserved && (confirmedChoice != solo || nativeSquad != squad || nativeSelf != self)))
        {
            bool firstReturn = !yielded;
            yielded = true;
            tacticalEnemy = null;
            confirmedChoice = solo;
            actualObserved = false;
            nativeSquad = squad;
            nativeSelf = self;
            string target = observationEnemy.EnemyProfileId;
            if (firstReturn) ActionObserved?.Invoke(target, "A13", "returned", observationFeature);
            ActionObserved?.Invoke(target, "A13", "native-decision", solo.ToString());
        }
    }

    internal void ObserveStartedAction(IBotAction action)
    {
        if (actualObserved || observationEnemy == null || !ReferenceEquals(observationEnemy, Bot.GoalEnemy)
            || Bot.Decision.CurrentCombatDecision != confirmedChoice) return;
        bool matches = Bot.ActiveLayer switch
        {
            ESAINLayer.Squad when yielded && nativeSelf == ESelfActionType.None && nativeSquad == Bot.Decision.CurrentSquadDecision => nativeSquad switch
            {
                ESquadDecision.Regroup => action is RegroupAction,
                ESquadDecision.Suppress => action is SuppressAction,
                ESquadDecision.Help or ESquadDecision.Search => action is SearchAction,
                ESquadDecision.GroupSearch => Bot.Squad.IAmLeader ? action is SearchAction : action is FollowSearchParty,
                ESquadDecision.PushSuppressedEnemy => action is RushEnemyAction,
                _ => false
            },
            ESAINLayer.Combat when yielded && nativeSelf == ESelfActionType.Surgery && action is DoSurgeryAction => true,
            ESAINLayer.Combat => confirmedChoice switch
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
                _ => false
            },
            _ => false
        };
        if (!matches) return;
        actualObserved = true;
        ActionObserved?.Invoke(observationEnemy.EnemyProfileId, yielded ? "A13" : observationFeature, "started", action.Name);
    }

    public override void ManualUpdate()
    {
        base.ManualUpdate();
        var enemy = observationEnemy;
        if (enemy == null || Time.time < nextProgress) return;
        if (!ReferenceEquals(enemy, Bot.GoalEnemy)) { ClearTacticalObservation(); return; }
        nextProgress = Time.time + .1f;
        bool owned = TacticalDecisionOwnsMovement && Bot.SAINLayersActive;
        bool productive = BotOwner.ShootData.Shooting && Bot.Decision.CurrentSelfDecision == ESelfActionType.None
            && !BotOwner.WeaponManager.Reload.Reloading && !BotOwner.WeaponManager.Selector.IsChanging;
        var path = Bot.Mover.ActivePath;
        string pause = Bot.Decision.CurrentSelfDecision != ESelfActionType.None || Bot.Decision.CurrentSquadDecision != ESquadDecision.None ? "native-priority"
            : Bot.Grenade.GrenadeDangerPoint != null ? "grenade-escape"
            : BotOwner.DoorOpener.Interacting || path?.Status == EBotMoveStatus.DoorInteraction ? "door"
            : BotOwner.WeaponManager.Reload.Reloading || BotOwner.WeaponManager.Selector.IsChanging || BotOwner.WeaponManager.Grenades.ThrowindNow ? "hands"
            : path?.Status == EBotMoveStatus.Paused || (tacticalChoice == ECombatDecision.Search && Bot.Search.CurrentState == ESearchMove.Wait) ? "path"
            : productive || Bot.ManualShoot.Shooting ? "shooting" : "";
        bool moving = tacticalChoice is ECombatDecision.RushEnemy or ECombatDecision.Search or ECombatDecision.SeekCover or ECombatDecision.ShiftCover;
        bool confirmedCover = tacticalChoice is ECombatDecision.SeekCover or ECombatDecision.ShiftCover
            && Bot.Cover.CoverInUse is { BotInThisCover: true } used && (used.Position - Bot.Position).sqrMagnitude <= 2.25f;
        bool arrived = owned && moving && (Time.time <= arrivalUntil || confirmedCover ||
            (tacticalChoice == ECombatDecision.Search && enemy.KnownPlaces.LastKnownPlace?.HasArrivedPersonal == true));
        var pos = Bot.Position;
        progress.Observe(Time.time, pos.x, pos.y, pos.z, owned, moving, tacticalChoice == ECombatDecision.Freeze || observationFeature == "A03", arrived, productive, pause);
        ProgressObserved?.Invoke(enemy.EnemyProfileId, observationFeature, progress.Current);
    }

    private void ClearTacticalObservation()
    {
        observationEnemy = null;
        observationFeature = null;
        requestFrame = -1;
        arrivalUntil = -1f;
        yielded = actualObserved = false;
        confirmedChoice = ECombatDecision.None;
        progress.Reset();
    }
}
