using System;
using EFT;
using SAIN.Components;
using SAIN.Helpers.Events;
using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.SubComponents.CoverFinder;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.Decision;

public class BotDecisionManager(SAINDecisionClass decisionClass) : BotSubClass<SAINDecisionClass>(decisionClass), IBotClass
{
    private const float DECISION_FREQUENCY = 1f / 10;
    private const float MELEE_CHARGE_COMMIT_TIME = 4f;
    private const float MELEE_CHARGE_MIN_PROGRESS = 0.75f;
    private const float MELEE_SWAP_RETRY_TIME = 2f;
    private const float COMMIT_TIME = 1.5f;
    private const float COMMIT_TIME_SHOOTING = 0.75f;
    private const float COMMIT_TIME_DOGFIGHT = 0.5f;

    // The rules run ten times a second, and one that fails for a single tick should not change what the bot is doing
    private const float CANDIDATE_STABLE_TIME = 0.3f;
    private const float CANDIDATE_HELD_TIME = 0.6f;

    public event Action<ECombatDecision, ESquadDecision, ESelfActionType, Enemy, BotComponent> OnDecisionMade;

    public ToggleEvent HasDecisionToggle { get; } = new ToggleEvent();

    public ECombatDecision CurrentCombatDecision { get; private set; }
    public ECombatDecision PreviousCombatDecision { get; private set; }
    public ESquadDecision CurrentSquadDecision { get; private set; }
    public ESquadDecision PreviousSquadDecision { get; private set; }
    public ESelfActionType CurrentSelfDecision { get; private set; }
    public ESelfActionType PreviousSelfDecision { get; private set; }

    public bool HasDecision
    {
        get { return HasDecisionToggle.Value; }
    }

    public float ChangeDecisionTime { get; private set; }

    public float TimeSinceChangeDecision
    {
        get { return Time.time - ChangeDecisionTime; }
    }

    public override void Init()
    {
        Bot.BotActivation.BotActiveToggle.OnToggle += resetDecisions;
        base.Init();
    }

    public override void ManualUpdate()
    {
        if (_nextGetDecisionTime < Time.time)
        {
            _nextGetDecisionTime = Time.time + DECISION_FREQUENCY;
            getDecision();
        }
    }

    public override void Dispose()
    {
        Bot.BotActivation.BotActiveToggle.OnToggle -= resetDecisions;
        base.Dispose();
    }

    private bool shallTagillaHammerAttack(Enemy enemy)
    {
        if (enemy == null)
        {
            return false;
        }

        bool alreadyAttacking = CurrentCombatDecision == ECombatDecision.MeleeAttack;
        ETagStatus status = Bot.Memory.Health.HealthStatus;

        if (!alreadyAttacking)
        {
            if (CurrentSelfDecision != ESelfActionType.None)
            {
                return false;
            }

            if (status != ETagStatus.Healthy && status != ETagStatus.Injured)
            {
                return false;
            }

            if (enemy.Path.PathToEnemyStatus != UnityEngine.AI.NavMeshPathStatus.PathComplete)
            {
                return false;
            }

            if (enemy.RealDistance < 35 && enemy.Path.PathLength < 30 && enemy.Status.VulnerableAction != EEnemyAction.None)
            {
                enemy.BotOwner.WeaponManager.Melee.ShallEndRun = false;
                BeginMeleeCharge(enemy);
                return true;
            }

            if (enemy.RealDistance < 20 && enemy.Path.PathLength < 15)
            {
                enemy.BotOwner.WeaponManager.Melee.ShallEndRun = false;
                BeginMeleeCharge(enemy);
                return true;
            }

            return false;
        }

        if (enemy.BotOwner.WeaponManager.Melee.ShallEndRun)
        {
            return false;
        }

        if (_meleeChargeEnemy != enemy)
        {
            BeginMeleeCharge(enemy);
        }

        UpdateGunDryState();

        if (!_gunIsDry)
        {
            if (enemy.Path.PathToEnemyStatus != UnityEngine.AI.NavMeshPathStatus.PathComplete)
            {
                return false;
            }

            if (
                Time.time - _meleeChargeStartTime > MELEE_CHARGE_COMMIT_TIME
                && enemy.Path.PathLength > _meleeChargeStartPathLength * MELEE_CHARGE_MIN_PROGRESS
            )
            {
                return false;
            }
        }

        if (status != ETagStatus.Dying && enemy.RealDistance < 40 && enemy.Path.PathLength < 35)
        {
            return true;
        }

        return false;
    }

    private float _nextMeleeSwapTime;

    private void UpdateGunDryState()
    {
        var weaponManager = BotOwner.WeaponManager;
        if (weaponManager == null || weaponManager.IsMelee)
        {
            return;
        }

        _gunIsDry = !weaponManager.HaveBullets;
    }

    private bool _gunIsDry;

    private void RequestMainWeapon()
    {
        if (!BotOwner.WeaponManager.IsMelee)
        {
            _nextMeleeSwapTime = 0f;
            return;
        }

        if (_gunIsDry)
        {
            // Nothing to switch to. Keep the melee weapon rather than drawing a weapon that cannot fire.
            return;
        }

        if (_nextMeleeSwapTime > Time.time)
        {
            return;
        }

        _nextMeleeSwapTime = Time.time + MELEE_SWAP_RETRY_TIME;
        BotOwner.WeaponManager.Selector.ChangeToMain();
    }

    private Enemy _meleeChargeEnemy;
    private float _meleeChargeStartTime;
    private float _meleeChargeStartPathLength;

    private void BeginMeleeCharge(Enemy enemy)
    {
        _meleeChargeEnemy = enemy;
        _meleeChargeStartTime = Time.time;
        _meleeChargeStartPathLength = enemy.Path.PathLength;
    }

    private void getDecision()
    {
        Enemy enemy = Bot.EnemyController.ChooseEnemy();

        if (Bot.Grenade.GrenadeReactionClass.ShallAvoidGrenade())
        {
            SetDecisions(ECombatDecision.AvoidGrenade, ESquadDecision.None, ESelfActionType.None, enemy);
            return;
        }

        if (enemy == null)
        {
            SetDecisions(ECombatDecision.None, ESquadDecision.None, ESelfActionType.None, enemy);
            return;
        }

        BaseClass.EnemyDecisions.DebugShallSearch = null;
        if (BaseClass.SelfActionDecisions.GetDecision(out ESelfActionType selfDecision, enemy))
        {
            SetDecisions(ECombatDecision.SeekCover, ESquadDecision.None, selfDecision, enemy);
            return;
        }

        // TODO: Tagilla stays locked on one person here, if another enemy is closer we need to switch over to him
        if (Bot.Info.Profile.WildSpawnType is WildSpawnType.bossTagilla or WildSpawnType.bossTagillaAgro)
        {
            if (shallTagillaHammerAttack(enemy))
            {
                SetDecisions(ECombatDecision.MeleeAttack, ESquadDecision.None, ESelfActionType.None, enemy);
                return;
            }

            RequestMainWeapon();
        }

        // Target selection already weighs zombies against armed enemies. Cover, search, rush and squad plans all assume an enemy that shoots back.
        if (enemy.IsZombie)
        {
            SetDecisions(ECombatDecision.FightZombies, ESquadDecision.None, ESelfActionType.None, enemy);
            return;
        }

        if (Bot.Decision.DogFightDecision.DogFightActive)
        {
            SetDecisions(ECombatDecision.DogFight, ESquadDecision.None, ESelfActionType.None, enemy);
            return;
        }

        if (BotOwner.WeaponManager.IsMelee)
        {
            SetDecisions(ECombatDecision.MeleeAttack, ESquadDecision.None, ESelfActionType.None, enemy);
            return;
        }

        if (ContinueMoveToCover())
        {
            // The run keeps the decision that started it. The self action check above found nothing to do, so none is carried through.
            SetDecisions(CurrentCombatDecision, ESquadDecision.None, ESelfActionType.None, enemy);
            return;
        }

        bool hasSquadDecision = BaseClass.SquadDecisions.GetDecision(out ESquadDecision squadDecision, enemy);
        if (Bot.Medical.HitByEnemy.TrySelectIncomingFireCover(enemy, hasSquadDecision ? squadDecision : ESquadDecision.None))
        {
            SetDecisions(ECombatDecision.SeekCover, ESquadDecision.None, ESelfActionType.None, enemy, true);
            Bot.Medical.HitByEnemy.RecordIncomingFireDecision(CurrentCombatDecision, enemy);
            return;
        }

        if (hasSquadDecision && !BaseClass.EnemyDecisions.NeedsPostDetour(enemy, squadDecision))
        {
            SetDecisions(ECombatDecision.None, squadDecision, ESelfActionType.None, enemy);
            return;
        }

        if (BaseClass.EnemyDecisions.GetDecision(out ECombatDecision combatDecision, enemy, Bot.EnemyController.KnownEnemies))
        {
            SetDecisions(combatDecision, ESquadDecision.None, ESelfActionType.None, enemy);
            return;
        }

        SetDecisions(ECombatDecision.None, ESquadDecision.None, ESelfActionType.None, enemy);
    }

    private void SetDecisions(ECombatDecision solo, ESquadDecision squad, ESelfActionType self, Enemy enemy, bool urgent = false)
    {
#if DEBUG
        if (SAINPlugin.DebugMode)
        {
            if (SAINPlugin.ForceSoloDecision != ECombatDecision.None)
            {
                solo = SAINPlugin.ForceSoloDecision;
            }

            if (SAINPlugin.ForceSquadDecision != ESquadDecision.None)
            {
                squad = SAINPlugin.ForceSquadDecision;
            }

            if (SAINPlugin.ForceSelfDecision != ESelfActionType.None)
            {
                self = SAINPlugin.ForceSelfDecision;
            }
        }
#endif

        if (!MayChangeTo(solo, squad, self, enemy, urgent))
        {
            BaseClass.EnemyDecisions.DropProposedTactic();
            return;
        }

        BaseClass.EnemyDecisions.ObserveNativeDecision(enemy, solo, squad, self);
        bool startsSearch = solo == ECombatDecision.Search && CurrentCombatDecision != ECombatDecision.Search;
        ECombatDecision wasSolo = CurrentCombatDecision;
        ESquadDecision wasSquad = CurrentSquadDecision;
        if (checkForNewDecision(solo, squad, self, enemy))
        {
            if (wasSolo != solo || wasSquad != squad)
            {
                _leftSolo = wasSolo;
                _leftSquad = wasSquad;
            }

            if (startsSearch && enemy != null)
            {
                enemy.Status.NumberOfSearchesStarted++;
            }

            bool hasDecision = solo != ECombatDecision.None || self != ESelfActionType.None || squad != ESquadDecision.None;

            if (hasDecision)
            {
                BotOwner.PatrollingData.Pause();
            }

            ChangeDecisionTime = Time.time;
            HasDecisionToggle.CheckToggle(hasDecision, ChangeDecisionTime);
            OnDecisionMade?.Invoke(solo, squad, self, enemy, Bot);
        }
    }

    // A new plan has to be urgent, or has to outlast both the current decision's commitment and a few ticks of its own
    private bool MayChangeTo(ECombatDecision solo, ESquadDecision squad, ESelfActionType self, Enemy enemy, bool urgent)
    {
        bool same = solo == CurrentCombatDecision && squad == CurrentSquadDecision && self == CurrentSelfDecision;
        if (same || urgent || enemy != _lastDecisionEnemy || EndsAtOnce() || IsUrgent(solo, squad, self))
        {
            _candidateSince = -1f;
            return true;
        }

        float time = Time.time;
        if (_candidateSince < 0f || solo != _candidateSolo || squad != _candidateSquad)
        {
            _candidateSolo = solo;
            _candidateSquad = squad;
            _candidateSince = time;
        }

        float held = time - _candidateSince;
        bool waited = held >= CANDIDATE_STABLE_TIME && time - ChangeDecisionTime >= GetCommitTime();
        // A plan the rules ask for tick after tick is no flicker. Going straight back to the decision just left still waits.
        bool goesBack = solo == _leftSolo && squad == _leftSquad;
        if (!waited && (goesBack || held < CANDIDATE_HELD_TIME))
        {
            return false;
        }

        _candidateSince = -1f;
        return true;
    }

    // These run their own steps and hand back when they are done
    private bool EndsAtOnce()
    {
        if (CurrentSquadDecision is ESquadDecision.CoverSquadThrow or ESquadDecision.WatchBuildingExit)
        {
            return true;
        }

        return CurrentSquadDecision == ESquadDecision.None
            && CurrentCombatDecision
                is ECombatDecision.None
                    or ECombatDecision.DoorTactic
                    or ECombatDecision.SquadTactic
                    or ECombatDecision.ThrowGrenade;
    }

    private bool IsUrgent(ECombatDecision solo, ESquadDecision squad, ESelfActionType self)
    {
        if (solo == ECombatDecision.None && squad == ESquadDecision.None && self == ESelfActionType.None)
        {
            return true;
        }

        // Starting or ending a heal or reload is decided by the self action rules, which have their own timers
        if (self != CurrentSelfDecision)
        {
            return true;
        }

        if (squad != ESquadDecision.None)
        {
            return squad is ESquadDecision.CoverSquadThrow or ESquadDecision.WatchBuildingExit;
        }

        if (BaseClass.EnemyDecisions.ProposesManeuver)
        {
            return true;
        }

        switch (solo)
        {
            case ECombatDecision.AvoidGrenade:
            case ECombatDecision.DogFight:
            case ECombatDecision.MeleeAttack:
            case ECombatDecision.FightZombies:
            case ECombatDecision.DebugNoDecision:
            // The rules ask for these only once, so a wait would lose them
            case ECombatDecision.ThrowGrenade:
            case ECombatDecision.ShiftCover:
            case ECombatDecision.DoorTactic:
            case ECombatDecision.SquadTactic:
                return true;

            // An enemy that can be shot is acted on at once. Leaving a shooting decision is what waits.
            case ECombatDecision.StandAndShoot:
            case ECombatDecision.ShootDistantEnemy:
                return CurrentCombatDecision is not (ECombatDecision.StandAndShoot or ECombatDecision.ShootDistantEnemy);

            case ECombatDecision.Retreat:
                return BotOwner.WeaponManager?.HaveBullets != true || BotOwner.Memory.IsUnderFire;

            case ECombatDecision.SeekCover:
            case ECombatDecision.RunAway:
                return BotOwner.Memory.IsUnderFire
                    && CurrentCombatDecision is not (ECombatDecision.SeekCover or ECombatDecision.Retreat or ECombatDecision.RunAway);

            default:
                return false;
        }
    }

    private float GetCommitTime()
    {
        if (CurrentSquadDecision != ESquadDecision.None)
        {
            return COMMIT_TIME;
        }

        switch (CurrentCombatDecision)
        {
            case ECombatDecision.StandAndShoot:
            case ECombatDecision.ShootDistantEnemy:
                return COMMIT_TIME_SHOOTING;

            case ECombatDecision.DogFight:
                return COMMIT_TIME_DOGFIGHT;

            // These end by their own rules
            case ECombatDecision.AvoidGrenade:
            case ECombatDecision.MeleeAttack:
            case ECombatDecision.FightZombies:
            case ECombatDecision.DebugNoDecision:
                return 0f;

            default:
                return COMMIT_TIME;
        }
    }

    private bool checkForNewDecision(
        ECombatDecision newSoloDecision,
        ESquadDecision newSquadDecision,
        ESelfActionType newSelfDecision,
        Enemy enemy
    )
    {
        bool newDecision = false;

        if (_lastDecisionEnemy != enemy)
        {
            _lastDecisionEnemy = enemy;
            newDecision = true;
        }

        if (newSoloDecision != CurrentCombatDecision)
        {
            PreviousCombatDecision = CurrentCombatDecision;
            CurrentCombatDecision = newSoloDecision;
            newDecision = true;
        }

        if (newSquadDecision != CurrentSquadDecision)
        {
            PreviousSquadDecision = CurrentSquadDecision;
            CurrentSquadDecision = newSquadDecision;
            newDecision = true;
        }

        if (newSelfDecision != CurrentSelfDecision)
        {
            PreviousSelfDecision = CurrentSelfDecision;
            CurrentSelfDecision = newSelfDecision;
            newDecision = true;
        }

        return newDecision;
    }

    private Enemy _lastDecisionEnemy;

    private ECombatDecision _leftSolo;
    private ESquadDecision _leftSquad;
    private ECombatDecision _candidateSolo;
    private ESquadDecision _candidateSquad;
    private float _candidateSince = -1f;

    public void ResetDecisions(bool active)
    {
        bool hasDecision = HasDecision;
        resetDecisions(false);
        if (active && hasDecision)
        {
            //BotOwner.CalcGoal();
        }
    }

    private void resetDecisions(bool value)
    {
        if (!value)
        {
            SetDecisions(ECombatDecision.None, ESquadDecision.None, ESelfActionType.None, null);
        }
    }

    private bool ContinueMoveToCover()
    {
        bool runningToCover = Bot.Decision.RunningToCover;
        if (!runningToCover)
        {
            return false;
        }

        if (!Bot.Mover.Moving)
        {
            return false;
        }

        if (Bot.Cover.HasCover)
        {
            return false;
        }

        float timeChangeDec = Bot.Decision.TimeSinceChangeDecision;
        if (timeChangeDec < 0.5f)
        {
            return true;
        }

        //if (timeChangeDec > 3 &&
        //    !Bot.BotStuck.BotHasChangedPosition)
        //{
        //    return false;
        //}

        CoverPoint coverMovingTo = Bot.Cover.CoverPoint_MovingTo;
        return coverMovingTo != null
            && coverMovingTo.PathDistanceStatus switch
            {
                CoverStatus.InCover => false,
                CoverStatus.CloseToCover => true,
                _ => !coverMovingTo.CoverData.IsBad,
            };
    }

    private float _nextGetDecisionTime;
}
