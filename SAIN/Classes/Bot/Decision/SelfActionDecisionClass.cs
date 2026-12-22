using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using SAIN.Components;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.Decision;

public class SelfActionDecisionClass : BotBase
{
    private const float AID_WISH_INTERVAL = 0.5f;
    private const float AID_WISH_LIMIT = 15f;
    private const float FIGHT_COMMIT_TIME = 30f;

    // The game waits five seconds between two uses
    private const float AID_PAUSE_LIMIT = 8f;
    private const float AID_CHAIN_LIMIT = 60f;
    private const float AID_START_LIMIT = 6f;
    private const float AID_USE_LIMIT = 30f;
    private const float COVER_WAIT = 6f;
    private const float COVER_WAIT_BLEEDING = 2.5f;

    private const float NEAR_ENEMY_DISTANCE = 10f;
    private const float NEAR_ENEMY_QUIET_TIME = 20f;
    private const float NEAR_ENEMY_QUIET_TIME_BLEEDING = 5f;

    public SelfActionDecisionClass(BotComponent sain)
        : base(sain) { }

    public ESelfActionType CurrentSelfAction
    {
        get { return Bot.Decision.CurrentSelfDecision; }
    }

    // The bot means to use first aid as soon as it can, so it should not walk off to search or push
    internal bool WantsFirstAid
    {
        get { return _needsFirstAid && !FightingOn && Time.time - _aidWishStart < AID_WISH_LIMIT; }
    }

    internal bool EnemyTooNearToHeal
    {
        get
        {
            float quietTime = HeavyBleeding ? NEAR_ENEMY_QUIET_TIME_BLEEDING : NEAR_ENEMY_QUIET_TIME;
            foreach (Enemy enemy in Bot.EnemyController.KnownEnemies)
            {
                if (
                    enemy != null
                    && enemy.CheckValid()
                    && (enemy.Seen || enemy.Heard)
                    && enemy.TimeSinceLastKnownUpdated < quietTime
                    && enemy.KnownDistance < NEAR_ENEMY_DISTANCE
                )
                {
                    return true;
                }
            }

            return false;
        }
    }

    internal float CoverWaitLimit
    {
        get { return HeavyBleeding ? COVER_WAIT_BLEEDING : COVER_WAIT; }
    }

    private bool HeavyBleeding
    {
        get { return Player.HealthController.FindActiveEffect<IHeavyBleeding>() != null; }
    }

    // A bot that left its treatment has chosen to fight. It only goes back to its meds this soon when it would otherwise die.
    private bool FightingOn
    {
        get
        {
            if (Time.time - _lastAidEnd > FIGHT_COMMIT_TIME)
            {
                return false;
            }

            return !Bot.Memory.Health.BadlyInjured && !Bot.Memory.Health.Dying && !HeavyBleeding;
        }
    }

    private bool _needsFirstAid;
    private float _nextAidWishTime;
    private float _aidWishStart;
    private float _lastAidEnd = -100f;

    private ESelfActionType _timedSelfAction;
    private float _aidPartStart;
    private float _aidChainStart;
    private float _lastAidUse;
    private bool _aidUsedInChain;
    private bool _aidUsedOnPart;

    public override void ManualUpdate()
    {
        base.ManualUpdate();
        if (_nextAidWishTime < Time.time)
        {
            UpdateAidWish();
        }
    }

    private void UpdateAidWish()
    {
        float now = Time.time;
        _nextAidWishTime = now + AID_WISH_INTERVAL;
        Enemy enemy = Bot.GoalEnemy;
        bool wanted = _needsFirstAid;
        _needsFirstAid = enemy != null && _firstAid.Needed(Bot, now);
        // The wait only counts while the bot has the peace to treat itself
        if (!wanted || BotOwner.Medecine?.Using == true || enemy?.IsVisible == true || Bot.Medical.TimeSinceShot < 2f)
        {
            _aidWishStart = now;
        }
    }

    public bool GetDecision(out ESelfActionType Decision, Enemy enemy)
    {
        if (enemy == null)
        {
            Decision = ESelfActionType.None;
            return false;
        }

        BotOwner botOwner = BotOwner;
        if (botOwner.WeaponManager?.Reload is { Reloading: true } reload)
        {
            _lastReloadTime = Time.time;
            if (Player.HandsController is Player.FirearmController firearm && CombatReload.LoadsOneAtATime(firearm))
            {
                // Keep seeking cover even if this reload outlives the generic action timer
                // or contact was restored while the bot was already reloading.
                reload.CheckReloadLongTime();
                if (reload.Reloading)
                {
                    if (CombatReload.NeedToDefend(enemy.IsVisible, enemy.CanShoot, Bot.Medical.TimeSinceShot))
                    {
                        Bot.SelfActions.BotCancelReload();
                    }

                    Decision = ESelfActionType.Reload;
                    return true;
                }
            }
        }

        if (CheckContinueSelfAction(out Decision, enemy))
        {
            return true;
        }

        if (botOwner.ShootData.Shooting)
        {
            Decision = ESelfActionType.None;
            return false;
        }

        if (CheckDoReload(enemy, Bot))
        {
            //botOwner.ShootData.BlockFor(1.0f);
            Decision = ESelfActionType.Reload;
            return true;
        }

        if (StartBotHeal(ref Decision))
        {
            _seekTreatmentUntil = 0f;
            return true;
        }

        // Keep the movement decision separate from the hands decision.
        return SeekingTreatmentCover && !enemy.IsVisible && !BotOwner.Memory.IsUnderFire;
    }

    private readonly SelfActionVariation _variation = new();
    private static readonly System.Func<double> _rollChoice = () => Random.value;

    private double MistakeChance
    {
        get { return Bot.Info.Profile.IsPMC ? CombatChoiceVariation.Probability(GlobalSettings.General, Bot.Info.Personality) : 0; }
    }

    private float _lastReloadTime;
    private readonly System.Collections.Generic.List<Magazine> _replacementMagazines = new();
    private readonly System.Collections.Generic.List<Ammo> _looseRounds = new();

    private bool CheckDoReload(Enemy enemy, BotComponent bot)
    {
        const float RELOAD_AMMORATIO_MIN_PEACE = 0.7f;
        const float RELOAD_AMMORATIO_MAX = 0.8f;

        if (Time.time - _lastReloadTime < 1f)
        {
            return false;
        }

        if (
            Player.HandsController is Player.FirearmController firearmController
            && (firearmController.IsInReloadOperation() || firearmController.IsInInteraction())
        )
        {
            return false;
        }

        BotOwner botOwner = bot.BotOwner;
        if (botOwner.Medecine?.Using == true)
        {
            return false;
        }

        var weaponManager = botOwner.WeaponManager;
        if (weaponManager == null)
        {
            return false;
        }

        if (weaponManager.IsMelee)
        {
            if (!weaponManager.Melee.ShallEndRun)
            {
                return false;
            }

            //bool holsterRefilled = ReloadClass.RefillMagsInSlot(EquipmentSlot.Holster, bot, weaponManager, 1, true);
            //bool secondRefilled = ReloadClass.RefillMagsInSlot(EquipmentSlot.SecondPrimaryWeapon, bot, weaponManager, 1, true);
            //bool primaryRefilled = ReloadClass.RefillMagsInSlot(EquipmentSlot.FirstPrimaryWeapon, bot, weaponManager, 1, true);
            //if (!holsterRefilled &&
            //    !secondRefilled &&
            //    !primaryRefilled)
            //{
            //    Logger.LogWarning("Cant refill weapons!");
            //    return false;
            //}
            if (weaponManager.Reload?.Reloading != true)
            {
                weaponManager.Selector.TryChangeWeapon(true);
            }

            return false;
        }

        var reload = weaponManager.Reload;
        if (reload == null)
        {
            return false;
        }

        if (reload.Reloading)
        {
            return false;
        }

        if (!weaponManager.IsReady)
        {
            return false;
        }

        if (weaponManager.ShootController?.CanStartReload() != true)
        {
            return false;
        }

        if (
            botOwner.WeaponManager.Malfunctions.HaveMalfunction()
            && botOwner.WeaponManager.Malfunctions.MalfunctionType() != Weapon.EMalfunctionState.Misfire
        )
        {
            return false;
        }

        _nextGetRatioTime = Time.time + 0.025f;
        _ammoRatio = getAmmoRatio(reload);

        bool tactical =
            enemy != null
            && GlobalSettings.General.TacticalLoadout.UseReloadTiming
            && TacticalRoleScope.Supports(Bot)
            && TacticalIntegration.Allows(Bot);
        double decisionRatio = _ammoRatio;
        if (tactical && Player.HandsController?.Item is Weapon held)
        {
            var mag = held.GetCurrentMagazine();
            bool usesMagazine = held.ReloadMode != Weapon.EReloadMode.OnlyBarrel;
            int capacity = held.Chambers.Length + (usesMagazine ? mag?.MaxCount ?? 0 : 0);
            if (capacity > 0)
            {
                decisionRatio = CombatCareChoice.AmmoRatio(
                    held.ChamberAmmoCount + (usesMagazine && mag?.IsAmmoCompatible(held.Chambers) == true ? mag.Count : 0),
                    capacity
                );
            }
        }

        bool rankReload = tactical && decisionRatio < .8 && !enemy.Events.OnSearch.Value;
        if (rankReload || CheckReloadRatiosCanReload(enemy, RELOAD_AMMORATIO_MIN_PEACE, RELOAD_AMMORATIO_MAX, _ammoRatio))
        {
            using var rifleCheck = new RifleReloadCheck(bot);
            if (TryReload(botOwner, reload, enemy, decisionRatio, rankReload, out bool deferred))
            {
                return true;
            }

            if (deferred)
            {
                return false;
            }

            if (
                enemy != null
                && enemy.IsVisible
                && enemy.RealDistance < 10f
                && !weaponManager.Selector.TryChangeWeapon(true)
                && weaponManager.Selector.CanChangeToMeleeWeapons
            )
            {
                weaponManager.Selector.ChangeToMelee();
            }
        }

        return false;
    }

    private bool TryReload(BotOwner botOwner, BotReload reload, Enemy enemy, double ammoRatio, bool rankReload, out bool deferred)
    {
        deferred = false;
        if (rankReload && Bot.Info.WeaponInfo.PendingSidearm)
        {
            deferred = true;
            return false;
        }

        var options = rankReload
            ? CombatCareChoice.RankReload(
                ammoRatio,
                enemy.IsVisible,
                Bot.Cover.CoverInUse?.BotInThisCover == true,
                Mathf.Min(enemy.Seen ? enemy.TimeSinceSeen : 999f, enemy.TimeSinceLastKnownUpdated),
                enemy.RealDistance,
                enemy.IsVisible && enemy.EnemyLookingAtMe,
                enemy.Status.VulnerableAction != SAIN.Models.Enums.EEnemyAction.None,
                Bot.Medical.TimeSinceShot < 1.5f
            )
            : default;
        bool mayDraw = rankReload && GlobalSettings.General.TacticalLoadout.TacticalWeaponSwitch;
        bool fallback =
            mayDraw
            && !options.PistolFirst
            && options.PistolFallback(ammoRatio == 0, enemy.IsVisible || enemy.TimeSinceLastKnownUpdated < 1.5f, enemy.RealDistance);
        if (mayDraw && options.PistolFirst && Bot.Info.WeaponInfo.TryRankedSidearm())
        {
            deferred = true;
            return false;
        }

        if (rankReload && !options.ReloadBeforeHold)
        {
            deferred = true;
            if (fallback)
            {
                Bot.Info.WeaponInfo.TryRankedSidearm();
            }

            return false;
        }

        // CanReload itself may switch weapons. Decide whether to keep firing first.
        if (
            enemy != null
            && Player.HandsController?.Item is Weapon ready
            && (
                CombatReload.KeepReady(
                    ready,
                    enemy.IsVisible,
                    enemy.CanShoot,
                    enemy.RealDistance,
                    botOwner.Memory.IsUnderFire,
                    Bot.Decision.CurrentCombatDecision == ECombatDecision.RushEnemy
                )
                || Bot.SelfActions.InterruptedReload.Active
                    && Bot.SelfActions.InterruptedReload.Hold(
                        ready,
                        botOwner.Memory.IsUnderFire
                            || Bot.Medical.TimeSinceShot < 3f
                            || enemy.Seen && enemy.TimeSinceSeen < 5f
                            || enemy.Heard && enemy.TimeSinceHeard < 3f
                    )
            )
        )
        {
            deferred = true;
            return false;
        }

        if (
            reload.CanReload(true, out var Magazine, out var list)
            && (Magazine != null || list?.Count > 0 && ReloadMagazineGain.HasRoomForLooseAmmo(Player.HandsController?.Item as Weapon))
        )
        {
            if (
                GlobalSettings.General.TacticalLoadout.CheckMagazineGain
                && TacticalRoleScope.Supports(Bot)
                && TacticalIntegration.Allows(Bot)
                && Player.HandsController?.Item is Weapon current
                && ReloadMagazineGain.KeepCurrent(
                    current,
                    Player.InventoryController,
                    ref Magazine,
                    ref list,
                    _replacementMagazines,
                    _looseRounds,
                    out _,
                    out _
                )
            )
            {
                deferred = true; // Keep firing. The native fallback may otherwise switch a usable weapon to melee.
                if (fallback)
                {
                    Bot.Info.WeaponInfo.TryRankedSidearm();
                }

                return false;
            }

            deferred = _variation.HoldReload(Time.time, MistakeChance, ammoRatio, enemy?.EnemyKnown == true, _rollChoice);
            if (deferred)
            {
                return false;
            }

            botOwner.ShootData.EndShoot();
            reload.Reloading = true;
            _lastReloadTime = Time.time;
            if (Magazine != null)
            {
                reload.ReloadMagazine(Magazine);
            }
            else if (list != null && list.Count > 0)
            {
                reload.ReloadAmmo(list);
            }

            return true;
        }

        if (fallback)
        {
            deferred = Bot.Info.WeaponInfo.TryRankedSidearm();
        }

        return false;
    }

    private static bool CheckReloadRatiosCanReload(
        Enemy enemy,
        float RELOAD_AMMORATIO_MIN_PEACE,
        float RELOAD_AMMORATIO_MAX,
        float ammoRatio
    )
    {
        if (ammoRatio > 0f)
        {
            if (ammoRatio >= RELOAD_AMMORATIO_MAX)
            {
                return false;
            }

            if (enemy == null)
            {
                if (ammoRatio < RELOAD_AMMORATIO_MIN_PEACE)
                {
                    return true;
                }

                return false;
            }

            if (enemy.Events.OnSearch.Value)
            {
                if (ammoRatio < 0.2f)
                {
                    return true;
                }

                if (ammoRatio > 0.5f)
                {
                    return false;
                }
            }

            //if (!CheckReloadByAmmoRemaining(enemy, ammoRatio))
            //{
            //    return false;
            //}
            // TODO: Test to see if this is too much and makes bots not reload often enough
            foreach (var knownEnemy in enemy.Bot.EnemyController.KnownEnemies)
            {
                if (!CheckReloadByAmmoRemaining(knownEnemy, ammoRatio))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private bool StartBotHeal(ref ESelfActionType Decision)
    {
        if (_nextCheckHealTime < Time.time)
        {
            if (TacticalFirstAid.Scoped(Bot))
            {
                _nextCheckHealTime = Time.time + .5f;
                Decision = ChooseCombatCare();
                return Decision != ESelfActionType.None;
            }

            const float TimeSinceShotToBlockHeal = 0.5f;
            float TimeSinceShot = Bot.Medical.TimeSinceShot;
            if (TimeSinceShot < TimeSinceShotToBlockHeal)
            {
                _nextCheckHealTime = Time.time + 0.2f;
                return false;
            }

            _nextCheckHealTime = Time.time + 2f;
            if (startUseStims())
            {
                Decision = ESelfActionType.Stims;
                return true;
            }

            if (startFirstAid())
            {
                if (ShouldDelayFirstAid())
                {
                    _nextCheckHealTime = Time.time + .25f;
                    return false;
                }

                Decision = ESelfActionType.FirstAid;
                return true;
            }

            if (Bot.Medical.Surgery.CheckCanStartUsingKit())
            {
                Decision = ESelfActionType.Surgery;
                return true;
            }
        }

        return false;
    }

    private bool ShouldDelayFirstAid()
    {
        double chance = MistakeChance;
        if (!(chance > 0))
        {
            return false;
        }

        var health = Player.HealthController;
        bool urgent =
            Bot.Memory.Health.BadlyInjured
            || Bot.Memory.Health.Dying
            || health.GetBodyPartHealth(EBodyPart.Head, false).Normalized <= .25f
            || health.GetBodyPartHealth(EBodyPart.Chest, false).Normalized <= .25f
            || health.FindActiveEffect<IHeavyBleeding>() != null;
        return _variation.HoldTreatment(Time.time, chance, urgent, _rollChoice);
    }

    private readonly TreatmentStartWatch _treatment = new();
    private float _seekTreatmentUntil;
    private float _nextTreatmentRoute;

    internal void AwaitNextSurgery()
    {
        if (CurrentSelfAction == ESelfActionType.Surgery)
        {
            _treatment.Begin(Time.time, true);
        }
    }

    internal void DeferTreatmentRoute()
    {
        _seekTreatmentUntil = 0f;
        _nextTreatmentRoute = Time.time + 4f;
    }

    internal bool SeekingTreatmentCover
    {
        get { return Time.time < _seekTreatmentUntil; }
    }

    private ESelfActionType ChooseCombatCare()
    {
        bool aid = CanUseFirstAid;
        bool stim = GetCanUseStims();
        bool surgery = Bot.Medical.Surgery.CheckCanStartUsingKit();
        float now = Time.time;
        aid &= !FightingOn && !Bot.SelfActions.FirstAidCooldown && _treatment.Ready(now, false);
        surgery &= _treatment.Ready(now, true);
        if (!aid && !stim && !surgery)
        {
            return ESelfActionType.None;
        }

        var cover = Bot.Cover.MedicalCoverAtFeet();
        var frame = new CombatCareChoice
        {
            Health = Bot.Memory.Health.HealthStatus switch
            {
                ETagStatus.Dying => .1,
                ETagStatus.BadlyInjured => .35,
                ETagStatus.Injured => .7,
                _ => 1,
            },
            Cover = cover != null,
            SinceHit = Bot.Medical.TimeSinceShot,
            Distance = 100000,
            Quiet = 999,
            Running = Bot.Decision.RunningToCover && Player.Velocity.magnitude > .5f,
            LegsHold = !Player.MovementContext.CanSprint,
            Meds = _firstAid.CountCarried(Bot),
        };
        Vector3? nearest = null;
        Vector3? fresh = null;
        float freshRange = float.MaxValue;
        float freshAge = 999f;
        foreach (var e in Bot.EnemyController.KnownEnemies)
        {
            if (e?.LastKnownPosition is not { } pos || e.TimeSinceLastKnownUpdated > 120f)
            {
                continue;
            }

            frame.Footsteps |= e.Hearing?.HeardNearbyFootstep(Time.time, Bot.Position) == true;
            frame.Visible |= e.IsVisible || e.InLineOfSight;
            float range = Mathf.Min(e.Path.PathLength, Vector3.Distance(Bot.Position, pos) * 1.3f);
            if (range < frame.Distance)
            {
                frame.Distance = range;
                frame.Quiet = e.TimeSinceLastKnownUpdated;
                nearest = pos;
            }

            if (e.TimeSinceLastKnownUpdated < 30 && range < 40 && range < freshRange)
            {
                fresh = pos;
                freshRange = range;
                freshAge = e.TimeSinceLastKnownUpdated;
            }
        }

        if (frame.Quiet >= 30 && fresh.HasValue)
        {
            nearest = fresh;
            frame.Distance = freshRange;
            frame.Quiet = freshAge;
        }

        if (nearest is { } enemy && frame.Quiet < 30)
        {
            frame.Exposed = !Physics.Linecast(
                enemy + Vector3.up * 1.5f,
                Bot.Position + Vector3.up * 1.3f,
                LayersMaskController.HighPolyWithTerrainMask
            );
            var destination = Bot.Cover.CoverInUse ?? Bot.Cover.CoverPoint_MovingTo;
            frame.CoverTowardEnemy =
                destination != null
                && cover == null
                && Vector3.Distance(destination.Position, enemy) < Vector3.Distance(Bot.Position, enemy) - 1.5f;
        }

        var choice = frame.Choose(aid, stim, surgery);
        var result = choice == ESelfActionType.FirstAid && ShouldDelayFirstAid() ? ESelfActionType.None : choice;
        string waiting = null;
        if (result is ESelfActionType.FirstAid or ESelfActionType.Surgery)
        {
            bool operating = result == ESelfActionType.Surgery;
            bool handsFree =
                !BotOwner.Medecine.Using
                && Player.HandsController is { } hands
                && hands is not IMedsController
                && !hands.IsInInteractionStrictCheck();
            bool safe = handsFree && Bot.Cover.CanStartTreatmentHere(firstAid: !operating);
            bool areaClear = !operating || safe && cover != null && Bot.Medical.Surgery.CheckAreaClearForSurgery();
            waiting = TreatmentStartWatch.Blocker(operating, handsFree, safe, cover != null, areaClear);
            if (
                waiting == "shelter"
                && now >= _nextTreatmentRoute
                && !frame.Visible
                && !BotOwner.Memory.IsUnderFire
                && Bot.Medical.TimeSinceShot >= .5f
            )
            {
                _seekTreatmentUntil = now + .65f;
            }

            if (waiting != null)
            {
                result = ESelfActionType.None;
            }
            else
            {
                _treatment.Begin(now, operating);
            }
        }

        return result;
    }

    private float _nextCheckHealTime;

    private bool CheckContinueSelfAction(out ESelfActionType Decision, Enemy enemy)
    {
        Decision = ESelfActionType.None;
        if (CurrentSelfAction != _timedSelfAction)
        {
            _timedSelfAction = CurrentSelfAction;
            _aidChainStart = _aidPartStart = Time.time;
            _aidUsedInChain = _aidUsedOnPart = false;
        }

        switch (CurrentSelfAction)
        {
            case ESelfActionType.FirstAid:
                return checkContinueFirstAid(out Decision);

            case ESelfActionType.Reload:
                if (checkContinueReload(_timeSinceChangeDecision, enemy))
                {
                    Decision = ESelfActionType.Reload;
                    //BotOwner.ShootData.BlockFor(0.05f);
                    return true;
                }

                return false;

            case ESelfActionType.Surgery:
                return checkContinueSurgery(out Decision);

            case ESelfActionType.Stims:
                return checkContinueStims(_timeSinceChangeDecision, out Decision);

            default:
                Decision = ESelfActionType.None;
                return false;
        }
    }

    private bool checkContinueReload(float timeSinceChange, Enemy enemy)
    {
        BotComponent bot = Bot;
        if (bot.Decision.CurrentSelfDecision != ESelfActionType.Reload)
        {
            return false;
        }

        if (timeSinceChange < 0.5f)
        {
            return true;
        }

        BotWeaponManager weaponManager = bot.BotOwner.WeaponManager;
        if (weaponManager == null)
        {
            return false;
        }

        BotReload reload = weaponManager.Reload;
        if (reload == null)
        {
            return false;
        }

        bool reloading = reload.Reloading;
        if (!reloading)
        {
            return false;
        }

        Weapon currentWeapon = weaponManager.CurrentWeapon;
        if (currentWeapon == null)
        {
            return false;
        }

        reload.CheckReloadLongTime();

        return reload.Reloading && timeSinceChange <= 8f;
    }

    private bool checkContinueSurgery(out ESelfActionType Decision)
    {
        if (BotOwner?.Medecine == null)
        {
            Decision = ESelfActionType.None;
            return false;
        }

        var medical = Bot.Medical;
        bool treating = BotOwner.Medecine.SurgicalKit.Using || Player.HandsController is IMedsController;
        if (medical.Surgery.Tactical && _treatment.TimedOut(Time.time, true, treating))
        {
            Bot.Cover.ClearMedicalCover();
            Decision = ESelfActionType.None;
            return false;
        }

        if (
            medical.Surgery.CheckAreaClearForSurgery()
            && (medical.Surgery.Tactical && BotOwner.Medecine.SurgicalKit.Using || !checkDecisionTooLong())
        )
        {
            Decision = ESelfActionType.Surgery;
            return true;
        }

        if (medical.Surgery.Tactical && BotOwner.Medecine.SurgicalKit.Using)
        {
            BotOwner.Medecine.SurgicalKit.CancelCurrent();
        }
        else
        {
            Bot.Medical.TryCancelHeal();
        }

        Decision = ESelfActionType.None;
        return false;
    }

    private bool checkContinueFirstAid(out ESelfActionType Decision)
    {
        Decision = ESelfActionType.None;
        if (BotOwner?.Medecine == null)
        {
            return false;
        }

        float now = Time.time;
        bool treating = BotOwner.Medecine.Using || Player.HandsController is IMedsController;
        if (treating)
        {
            _aidUsedInChain = _aidUsedOnPart = true;
            _lastAidUse = now;
        }

        if (_firstAid.Interrupted)
        {
            EndFirstAid(now + .5f);
            return false;
        }

        bool partDone = IsAidPartDone(now, treating);
        if (partDone && !ShallTreatNextPart(now, treating))
        {
            if (treating)
            {
                Bot.Medical.TryCancelHeal();
            }

            // Surgery or a stimulant that is due gets its turn in this same tick, before a fight decision can start
            EndFirstAid(_aidUsedInChain ? 0f : now + .5f);
            return false;
        }

        if (partDone)
        {
            _aidPartStart = now;
            _aidUsedOnPart = false;
            _treatment.Begin(now, false);
        }

        Decision = ESelfActionType.FirstAid;
        return true;
    }

    private bool IsAidPartDone(float now, bool treating)
    {
        if (TacticalFirstAid.Scoped(Bot) && _treatment.TimedOut(now, false, treating))
        {
            return true;
        }

        float elapsed = now - _aidPartStart;
        if (treating)
        {
            return elapsed > AID_USE_LIMIT;
        }

        return _aidUsedOnPart || elapsed > AID_START_LIMIT + CoverWaitLimit;
    }

    // The decision is kept through the game's pause so the bot does not walk out with wounds it comes back to treat
    private bool ShallTreatNextPart(float now, bool treating)
    {
        if (treating || !_aidUsedInChain || now - _lastAidUse > AID_PAUSE_LIMIT || now - _aidChainStart > AID_CHAIN_LIMIT)
        {
            return false;
        }

        if (Bot.Medical.TimeSinceShot < 0.66f || EnemyTooNearToHeal || !_firstAid.Needed(Bot, now))
        {
            return false;
        }

        foreach (Enemy enemy in Bot.EnemyController.KnownEnemies)
        {
            if (enemy != null && enemy.CheckValid() && enemy.InLineOfSight)
            {
                return false;
            }
        }

        return true;
    }

    private void EndFirstAid(float nextHealCheck)
    {
        if (_aidUsedInChain)
        {
            _lastAidEnd = Time.time;
        }

        _nextCheckHealTime = nextHealCheck;
        _timedSelfAction = ESelfActionType.None;
        UpdateAidWish();
    }

    private bool checkContinueStims(float timeSinceChange, out ESelfActionType Decision)
    {
        if (BotOwner?.Medecine == null)
        {
            Decision = ESelfActionType.None;
            return false;
        }

        if (timeSinceChange > 3f)
        {
            Bot.Medical.TryCancelHeal();
            //TryFixBusyHands();
            Decision = ESelfActionType.None;
            return false;
        }

        Decision = ESelfActionType.Stims;
        return true;
    }

    private float _timeSinceChangeDecision
    {
        get { return Time.time - Bot.Decision.ChangeDecisionTime; }
    }

    private bool checkDecisionTooLong()
    {
        return Time.time - Bot.Decision.ChangeDecisionTime > 60f;
    }

    public bool GetCanUseStims()
    {
        var stims = BotOwner.Medecine?.Stimulators;
        return stims?.HaveSmt == true && Time.time - stims.LastEndUseTime > 3f && stims?.CanUseNow() == true;
    }

    public bool CanUseFirstAid
    {
        get { return _firstAid.Ready(Bot, Time.time); }
    }

    private readonly TacticalFirstAid _firstAid = new();

    internal TacticalFirstAid AidReceipt
    {
        get { return _firstAid; }
    }

    internal bool HasFractureTreatment()
    {
        return TacticalFirstAid.Scoped(Bot) && _firstAid.TryFracture(Bot, false, Time.time);
    }

    private bool startUseStims()
    {
        if (!GetCanUseStims())
        {
            return false;
        }

        if (!Bot.Memory.Health.Dying && !Bot.Memory.Health.BadlyInjured)
        {
            return false;
        }

        if (Bot.EnemyController.AtPeace)
        {
            return true;
        }

        if (Bot.Decision.RunningToCover)
        {
            return true;
        }

        foreach (Enemy enemy in Bot.EnemyController.KnownEnemies)
        {
            if (!ShallUseStimsCheckEnemy(enemy))
            {
                return false;
            }
        }

        return true;
    }

    private bool startFirstAid()
    {
        if (Bot.Medical.TimeSinceShot < 0.66f)
        {
            return false;
        }

        if (!CanUseFirstAid || FightingOn || EnemyTooNearToHeal)
        {
            return false;
        }

        foreach (Enemy enemy in Bot.EnemyController.KnownEnemies)
        {
            if (!ShallFirstAidCheckEnemy(enemy))
            {
                return false;
            }
        }

        return true;
    }

    private static bool ShallUseStimsCheckEnemy(Enemy enemy)
    {
        if (enemy == null)
        {
            return true;
        }

        if (!enemy.Seen && !enemy.Heard)
        {
            return true;
        }

        if (enemy.InLineOfSight)
        {
            return false;
        }

        float timeSinceLastKnownUpdated = enemy.TimeSinceLastKnownUpdated;
        if (!enemy.Seen && timeSinceLastKnownUpdated > 3f)
        {
            return true;
        }

        return enemy.EPathDistance switch
        {
            EPathDistance.VeryClose => timeSinceLastKnownUpdated > 6f,
            EPathDistance.Close => timeSinceLastKnownUpdated > 3f,
            EPathDistance.Mid => enemy.TimeSinceSeen > 2f,
            EPathDistance.Far => true,
            EPathDistance.VeryFar => true,
            _ => false,
        };
    }

    private bool ShallFirstAidCheckEnemy(Enemy enemy)
    {
        if (enemy == null || !enemy.CheckValid())
        {
            return true;
        }

        if (!enemy.Seen && !enemy.Heard)
        {
            return true;
        }

        if (enemy.InLineOfSight)
        {
            return false;
        }

        float timeSinceLastKnownUpdated = enemy.TimeSinceLastKnownUpdated;
        ETagStatus healthStatus = Bot.Memory.Health.HealthStatus;
        if (healthStatus != ETagStatus.BadlyInjured && healthStatus != ETagStatus.Dying && !enemy.Seen && timeSinceLastKnownUpdated > 8f)
        {
            return true;
        }

        return healthStatus switch
        {
            ETagStatus.Injured => enemy.EPathDistance switch
            {
                EPathDistance.VeryClose => timeSinceLastKnownUpdated > 20f && (!enemy.Seen || enemy.TimeSinceSeen > 20f),
                EPathDistance.Close => timeSinceLastKnownUpdated > 15f && (!enemy.Seen || enemy.TimeSinceSeen > 15f),
                EPathDistance.Mid => enemy.TimeSinceSeen > 8f && (!enemy.Seen || enemy.TimeSinceSeen > 8f),
                EPathDistance.Far => enemy.TimeSinceSeen > 5f && (!enemy.Seen || enemy.TimeSinceSeen > 5f),
                EPathDistance.VeryFar => enemy.TimeSinceSeen > 3f && (!enemy.Seen || enemy.TimeSinceSeen > 3f),
                _ => false,
            },
            ETagStatus.BadlyInjured => enemy.EPathDistance switch
            {
                EPathDistance.VeryClose => timeSinceLastKnownUpdated > 18 && (!enemy.Seen || enemy.TimeSinceSeen > 18),
                EPathDistance.Close => timeSinceLastKnownUpdated > 12 && (!enemy.Seen || enemy.TimeSinceSeen > 12),
                EPathDistance.Mid => timeSinceLastKnownUpdated > 6 && (!enemy.Seen || enemy.TimeSinceSeen > 6),
                EPathDistance.Far => timeSinceLastKnownUpdated > 4 && (!enemy.Seen || enemy.TimeSinceSeen > 4),
                EPathDistance.VeryFar => timeSinceLastKnownUpdated > 2 && (!enemy.Seen || enemy.TimeSinceSeen > 2),
                _ => false,
            },
            ETagStatus.Dying => enemy.EPathDistance switch
            {
                EPathDistance.VeryClose => timeSinceLastKnownUpdated > 15 && (!enemy.Seen || enemy.TimeSinceSeen > 15),
                EPathDistance.Close => timeSinceLastKnownUpdated > 10 && (!enemy.Seen || enemy.TimeSinceSeen > 10),
                EPathDistance.Mid => timeSinceLastKnownUpdated > 4 && (!enemy.Seen || enemy.TimeSinceSeen > 4),
                EPathDistance.Far => timeSinceLastKnownUpdated > 3 && (!enemy.Seen || enemy.TimeSinceSeen > 3),
                EPathDistance.VeryFar => timeSinceLastKnownUpdated > 2 && (!enemy.Seen || enemy.TimeSinceSeen > 2),
                _ => false,
            },
            _ => false,
        };
    }

    private static bool CheckReloadByAmmoRemaining(Enemy enemy, float ammoRatio)
    {
        const float RELOAD_AMMORATIO_UPPER = 0.66f;
        //const float RELOAD_AMMORATIO_UPPER_TimeSinceSeen = 15f;
        //const float RELOAD_AMMORATIO_UPPER_DIST_ENEMY_VeryClose = 90f;
        //const float RELOAD_AMMORATIO_UPPER_DIST_ENEMY_Close = 12f;
        //const float RELOAD_AMMORATIO_UPPER_DIST_ENEMY_Mid = 6f;
        const float RELOAD_AMMORATIO_UPPER_DIST_ENEMY_Far = 3f;
        const float RELOAD_AMMORATIO_UPPER_DIST_ENEMY_VeryFar = 3f;

        const float RELOAD_AMMORATIO_MID = 0.5f;
        //const float RELOAD_AMMORATIO_MID_TimeSinceSeen = 20f;
        //const float RELOAD_AMMORATIO_MID_DIST_ENEMY_VeryClose = 60;
        //const float RELOAD_AMMORATIO_MID_DIST_ENEMY_Close = 8f;
        const float RELOAD_AMMORATIO_MID_DIST_ENEMY_Mid = 4f;
        const float RELOAD_AMMORATIO_MID_DIST_ENEMY_Far = 2f;
        const float RELOAD_AMMORATIO_MID_DIST_ENEMY_VeryFar = 2f;

        const float RELOAD_AMMORATIO_LOW = 0.25f;
        //const float RELOAD_AMMORATIO_LOW_TimeSinceSeen = 4f;
        //const float RELOAD_AMMORATIO_LOW_DIST_ENEMY_VeryClose = 2f;
        const float RELOAD_AMMORATIO_LOW_DIST_ENEMY_Close = 2f;
        const float RELOAD_AMMORATIO_LOW_DIST_ENEMY_Mid = 1f;
        const float RELOAD_AMMORATIO_LOW_DIST_ENEMY_Far = 1f;
        const float RELOAD_AMMORATIO_LOW_DIST_ENEMY_VeryFar = 1f;

        const float RELOAD_AMMORATIO_MINIMUM_TIMESINCESEEN = 2f;

        if (enemy.Seen && enemy.TimeSinceSeen < 2f)
        {
            return false;
        }

        float timeSinceSeen = enemy.TimeSinceSeen;

        EPathDistance distance = enemy.EPathDistance;

        if (ammoRatio > RELOAD_AMMORATIO_UPPER)
        {
            switch (distance)
            {
                case EPathDistance.VeryClose:
                    return false;

                case EPathDistance.Close:
                    return false;

                case EPathDistance.Mid:
                    return false;

                case EPathDistance.Far:
                    if (timeSinceSeen > RELOAD_AMMORATIO_UPPER_DIST_ENEMY_Far)
                    {
                        return true;
                    }

                    break;

                case EPathDistance.VeryFar:
                    if (timeSinceSeen > RELOAD_AMMORATIO_UPPER_DIST_ENEMY_VeryFar)
                    {
                        return true;
                    }

                    break;
            }

            return false;
        }

        if (ammoRatio > RELOAD_AMMORATIO_MID)
        {
            return distance switch
            {
                EPathDistance.VeryClose => false,
                EPathDistance.Close => false,
                EPathDistance.Mid => timeSinceSeen > RELOAD_AMMORATIO_MID_DIST_ENEMY_Mid,
                EPathDistance.Far => timeSinceSeen > RELOAD_AMMORATIO_MID_DIST_ENEMY_Far,
                EPathDistance.VeryFar => timeSinceSeen > RELOAD_AMMORATIO_MID_DIST_ENEMY_VeryFar,
                _ => false,
            };
        }

        if (!enemy.Seen && !enemy.Status.ShotAtMe && !enemy.Status.ShotMe)
        {
            return true;
        }

        if (ammoRatio > RELOAD_AMMORATIO_LOW)
        {
            switch (distance)
            {
                case EPathDistance.VeryClose:
                    return false;

                case EPathDistance.Close:
                    if (timeSinceSeen > RELOAD_AMMORATIO_LOW_DIST_ENEMY_Close)
                    {
                        return true;
                    }

                    break;

                case EPathDistance.Mid:
                    if (timeSinceSeen > RELOAD_AMMORATIO_LOW_DIST_ENEMY_Mid)
                    {
                        return true;
                    }

                    break;

                case EPathDistance.Far:
                    if (timeSinceSeen > RELOAD_AMMORATIO_LOW_DIST_ENEMY_Far)
                    {
                        return true;
                    }

                    break;

                case EPathDistance.VeryFar:
                    if (timeSinceSeen > RELOAD_AMMORATIO_LOW_DIST_ENEMY_VeryFar)
                    {
                        return true;
                    }

                    break;
            }

            return false;
        }

        if (timeSinceSeen > RELOAD_AMMORATIO_MINIMUM_TIMESINCESEEN)
        {
            return true;
        }

        return false;
    }

    public bool LowOnAmmo(float ratio = 0.3f)
    {
        return AmmoRatio < ratio;
    }

    public float AmmoRatio
    {
        get
        {
            if (_nextGetRatioTime < Time.time)
            {
                _nextGetRatioTime = Time.time + 0.025f;
                _ammoRatio = getAmmoRatio(BotOwner.WeaponManager?.Reload);
            }

            return _ammoRatio;
        }
    }

    private float getAmmoRatio(BotReload reload)
    {
        float ratio = _ammoRatio;
        try
        {
            if (reload != null)
            {
                int currentAmmo = reload.BulletCount;
                if (
                    currentAmmo > 0
                    && TacticalRoleScope.OwnsNativeCorrections(Bot)
                    && GlobalSettings.General.TacticalLoadout.CheckMagazineGain
                    && BotOwner.WeaponManager.CurrentWeapon is Weapon held
                    && ReloadMagazineGain.NonfeedingMagazine(held)
                )
                {
                    currentAmmo = held.ChamberAmmoCount;
                }

                int maxAmmo = reload.MaxBulletCount;
                // The game reports a capacity of 0 when no firearm is in the hands
                ratio = maxAmmo > 0 ? (float)currentAmmo / maxAmmo : 0f;
            }
        }
        catch
        {
            // I HATE THIS STUPID BUG
        }

        return ratio;
    }

    private float _ammoRatio;
    private float _nextGetRatioTime;
}
