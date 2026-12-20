using System;
using System.Collections.Generic;
using EFT;
using SAIN.Components;
using SAIN.Helpers;
using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.GlobalSettings;
using SAIN.Preset.Shared.GlobalSettings.Categories;
using SAIN.Preset.Shared.Models;
using SAIN.Preset.Shared.Models.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.Classes.Info;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.WeaponFunction;

public partial class SAINBotSuppressClass : BotComponentClassBase
{
    public event Action<ESuppressionState> OnSuppressionStateChanged;

    public Enemy LastSuppressByEnemy { get; private set; }

    public ESuppressionState CurrentState { get; private set; }
    public ESuppressionState LastState { get; private set; }
    public float SuppressionNumber { get; private set; }

    public bool IsSuppressed
    {
        get { return CurrentState >= ESuppressionState.Medium; }
    }

    public bool IsHeavySuppressed
    {
        get { return CurrentState >= ESuppressionState.Heavy; }
    }

    public SAINBotSuppressClass(BotComponent sain)
        : base(sain)
    {
        TickRequirement = ESAINTickState.OnlyNoSleep;
    }

    public override void Init()
    {
        Bot.EnemyController.Events.OnEnemyRemoved += EnemyRemoved;
        base.Init();
    }

    public override void ManualUpdate()
    {
        if (_foliageCue != null && (Time.time > _foliageUntil || _foliageCue.IsVisible
            || !_foliageCue.EnemyKnown || !ReferenceEquals(_foliageCue, Bot.GoalEnemy)))
        {
            _foliageCue = null;
        }
        checkState();
        decaySuppression();
        CheckEndSuppression();
        base.ManualUpdate();
    }

    private void CheckEndSuppression()
    {
        if (SuppressingTarget)
        {
            if (EnemyBeingSuppressed?.EnemyPlayer?.HealthController?.IsAlive != true)
            {
                ResetSuppressing();
            }
            else if (!Bot.HasEnemy)
            {
                ResetSuppressing();
            }
            else if (_suppressTime < Time.time || _firingAtSound && !CanContinueFoliageBurst())
            {
                ResetSuppressing();
            }
            else if (!_firingAtSound)
            {
                UpdateSuppressionVector();
            }
        }
    }

    private void UpdateSuppressionVector()
    {
        Enemy enemy = EnemyBeingSuppressed;
        if (enemy == null)
        {
            ResetSuppressing();
            return;
        }

        var suppressionTarget = enemy.SuppressionTarget;
        if (suppressionTarget == null)
        {
            ResetSuppressing();
            return;
        }

        Bot.ManualShoot.ShootPosition = suppressionTarget.Value;
    }

    public override void Dispose()
    {
        Bot.EnemyController.Events.OnEnemyRemoved -= EnemyRemoved;
        base.Dispose();
    }

    private Enemy EnemyBeingSuppressed;

    public bool TrySuppressAnyEnemy(
        Enemy priorityEnemy,
        EnemyList knownEnemies,
        float minimumAmmoRatio = 0.33f,
        int minimumBullets = 2,
        bool withBehaviorChecks = true
    )
    {
        if (!TacticalPresetPermissions.Suppress)
        {
            if (SuppressingTarget)
            {
                ResetSuppressing();
            }

            return false;
        }

        if (!Bot.Info.PersonalitySettings.General.TARGET_SUPPRESS_TOGGLE)
        {
            if (SuppressingTarget)
            {
                ResetSuppressing();
            }

            return false;
        }

        if (Bot.Decision.CurrentSelfDecision == ESelfActionType.Reload)
        {
            if (SuppressingTarget)
            {
                ResetSuppressing();
            }

            return false;
        }

        if (
            Bot.Mover.Running
            && (
                Bot.Mover.ActivePath.CurrentSprintStatus == EBotSprintStatus.Running
                || Bot.Mover.ActivePath.CurrentSprintStatus == EBotSprintStatus.Turning
            )
        )
        {
            if (SuppressingTarget)
            {
                ResetSuppressing();
            }

            return false;
        }

        float ratio = CalcAmmoRatio(BotOwner, out int currentAmmo);
        if (Disciplined)
        {
            minimumAmmoRatio = Mathf.Max(.6f, minimumAmmoRatio);
        }

        bool ammoGoodForSupp = ratio >= minimumAmmoRatio && currentAmmo >= minimumBullets;
        if (!ammoGoodForSupp)
        {
            ResetSuppressing();
            return false;
        }

        if (SuppressingTarget)
        {
            CheckEndSuppression();
        }

        if (SuppressingTarget && _suppressTime > Time.time)
        {
            return true;
        }

        // Always check priority enemy first
        if (TrySuppressEnemy(priorityEnemy, withBehaviorChecks))
        {
            _nextChangeSuppTargetTime = Time.time + CHANGE_SUPP_TARGET_FREQ;
            return true;
        }

        // Try to keep suppressing the same target if possible
        if (LastSuppressedEnemy != null)
        {
            if (!LastSuppressedEnemy.EnemyKnown || !Enemy.IsEnemyValid(Bot.ProfileId, LastSuppressedEnemy.EnemyPlayerComponent))
            {
                LastSuppressedEnemy = null;
            }
            else if (TrySuppressEnemy(LastSuppressedEnemy, withBehaviorChecks))
            {
                _nextChangeSuppTargetTime = Time.time + CHANGE_SUPP_TARGET_FREQ;
                return true;
            }
        }

        // Frequency limit to stop rapidly changing targets
        if (_nextChangeSuppTargetTime > Time.time)
        {
            ResetSuppressing();
            return false;
        }

        knownEnemies.SortBy(EnemyList.EBotListSortType.VisiblePathPointDistanceToEnemy);
        foreach (Enemy enemy in knownEnemies)
        {
            if (TrySuppressEnemy(enemy, withBehaviorChecks))
            {
                _nextChangeSuppTargetTime = Time.time + CHANGE_SUPP_TARGET_FREQ;
                return true;
            }
        }

        ResetSuppressing();
        return false;
    }

    private const float CHANGE_SUPP_TARGET_FREQ = 0.5f;
    private float _nextChangeSuppTargetTime;

    public static float CalcAmmoRatio(BotOwner botowner, out int currentAmmoCount)
    {
        return CalcAmmoRatio(botowner, out currentAmmoCount, out _);
    }

    internal static float CalcAmmoRatio(BotOwner botowner, out int currentAmmoCount, out int capacity)
    {
        capacity = 0;
        var weaponManager = botowner?.WeaponManager;
        if (weaponManager == null || weaponManager.Reload == null)
        {
            currentAmmoCount = 0;
            return 0f;
        }

        // eft code lacks a null ref check
        var item = weaponManager.ShootController?.Item;
        if (item == null)
        {
            currentAmmoCount = 0;
            return 0f;
        }

        currentAmmoCount = weaponManager.Reload.BulletCount;
        // EFT's native count includes the chamber. MaxBulletCount dereferences the magazine during a swap.
        capacity =
            item.ReloadMode == EFT.InventoryLogic.Weapon.EReloadMode.OnlyBarrel
                ? item.Chambers?.Length ?? 0
                : item.GetCurrentMagazine()?.MaxCount ?? 0;
        return capacity > 0 ? (float)currentAmmoCount / capacity : 0f;
    }

    public float TimeSinceSeenToSuppress
    {
        get { return Bot.Info.PersonalitySettings.General.TimeSinceSeenToSuppress; }
    }

    public float TimeSinceShotAtToSuppress
    {
        get { return Bot.Info.PersonalitySettings.General.TimeSinceShotAtToSuppress; }
    }

    public float TimeSinceShotToSuppress
    {
        get { return Bot.Info.PersonalitySettings.General.TimeSinceShotToSuppress; }
    }

    public bool TrySuppressEnemy(Enemy Enemy, bool withBehaviorChecks = true)
    {
        if (Enemy != null && !Enemy.IsZombie && !Enemy.IsVisible)
        {
            if (_foliageCue != null && ReferenceEquals(_foliageCue, Enemy) && TryFoliageBurst(Enemy))
            {
                return true;
            }

            if (withBehaviorChecks && !CanSuppressEnemy(Enemy))
            {
                return false;
            }

            Vector3? suppressTarget = Enemy.SuppressionTarget;
            if (suppressTarget != null)
            {
                if (FoliageInTheWay(suppressTarget.Value, Enemy))
                {
                    return false;
                }

                return Bot.Suppression.SuppressPosition(suppressTarget.Value, Enemy);
            }
        }

        return false;
    }

    private const float FOLIAGE_CHECK_INTERVAL = 0.25f;
    private const float MUZZLE_FOLIAGE_RADIUS = 0.05f;
    private const float OWN_FOLIAGE_MAX_DEPTH = 1f;
    private readonly Dictionary<string, (float NextCheckTime, bool InTheWay)> _foliageChecks = [];

    private bool FoliageInTheWay(Vector3 target, Enemy enemy)
    {
        float time = Time.time;
        if (_foliageChecks.TryGetValue(enemy.EnemyProfileId, out var check) && time < check.NextCheckTime)
        {
            return check.InTheWay;
        }

        bool inTheWay = FindFoliage(target);
        _foliageChecks[enemy.EnemyProfileId] = (time + FOLIAGE_CHECK_INTERVAL, inTheWay);
        return inTheWay;
    }

    // The suppression point is found with rays that pass through leaves, so a bot behind a tree would fire into the tree.
    // A ray that starts inside a tree never meets it, so the bot's own tree is measured from the far end
    private bool FindFoliage(Vector3 target)
    {
        Vector3 muzzle = Bot.Transform.WeaponData.FirePort;
        Vector3 toTarget = target - muzzle;
        float distance = toTarget.magnitude;
        if (distance < 0.1f)
        {
            return false;
        }

        Vector3 direction = toTarget / distance;
        LayerMask foliage = LayersMaskController.Foliage;
        if (Physics.Raycast(muzzle, direction, distance, foliage, QueryTriggerInteraction.Collide))
        {
            return true;
        }

        return Physics.CheckSphere(muzzle, MUZZLE_FOLIAGE_RADIUS, foliage, QueryTriggerInteraction.Collide)
            && Physics.Raycast(target, -direction, out RaycastHit exit, distance, foliage, QueryTriggerInteraction.Collide)
            && distance - exit.distance > OWN_FOLIAGE_MAX_DEPTH;
    }

    private bool CanSuppressEnemy(Enemy Enemy)
    {
        float cap = Disciplined ? 3f : float.PositiveInfinity;
        if (Enemy.Seen && Enemy.TimeSinceSeen <= Mathf.Min(cap, TimeSinceSeenToSuppress))
        {
            return true;
        }

        var status = Enemy.Status;
        if (status.ShotAtMe && Time.time - status.TimeLastShotAtMe <= Mathf.Min(cap, TimeSinceShotAtToSuppress))
        {
            return true;
        }

        if (status.ShotMe && Time.time - status.TimeLastShotMe <= Mathf.Min(cap, TimeSinceShotToSuppress))
        {
            return true;
        }

        return false;
    }

    public bool SuppressPosition(Vector3 position, Enemy Enemy)
    {
        if (
            Enemy == null
            || Time.time < _suppressionPauseUntil && Disciplined
            || !Bot.ManualShoot.TryShoot(Enemy, position, true, EShootReason.Suppress)
        )
        {
            ResetSuppressing();
            return false;
        }

        // A regular suppression action can win while a sound reaction is pending.
        _foliageCue = null;
        SuppressingTarget = true;
        Enemy.Status.EnemyIsSuppressed = true;
        EnemyBeingSuppressed = Enemy;
        if (_suppressTime < Time.time)
        {
            float timeAdd;
            bool isMachineGun = Bot.Info.WeaponInfo.EWeaponClass == EWeaponClass.machinegun;
            timeAdd = isMachineGun ? 0.1f : 0.25f;
            _suppressTime = Time.time + timeAdd * UnityEngine.Random.Range(0.66f, 1.33f);
        }

        return true;
    }

    public void ResetSuppressing()
    {
        bool resetManual = !_firingAtSound || OwnsFoliageShot();
        _firingAtSound = false;
        if (EnemyBeingSuppressed != null)
        {
            EnemyBeingSuppressed.Status.EnemyIsSuppressed = false;
            LastSuppressedEnemy = EnemyBeingSuppressed;
            EnemyBeingSuppressed = null;
        }

        SuppressingTarget = false;
        if (resetManual)
        {
            Bot.ManualShoot.Reset();
        }
        _suppressTime = 0;
    }

    private Enemy LastSuppressedEnemy;

    public bool SuppressingTarget;

    private bool Disciplined
    {
        get
        {
            return GlobalSettings.General.TacticalLoadout.DisciplineSuppression
                && TacticalRoleScope.Supports(Bot)
                && TacticalIntegration.Allows(Bot);
        }
    }

    private int _suppressionRounds;
    private float _lastSuppressionShot;
    private float _suppressionPauseUntil;

    internal void OnConfirmedShot()
    {
        if (Bot.ManualShoot.Reason != EShootReason.Suppress || !Disciplined)
        {
            return;
        }

        float now = Time.time;
        if (now - _lastSuppressionShot > 1.5f)
        {
            _suppressionRounds = 0;
        }

        _lastSuppressionShot = now;
        if (++_suppressionRounds < 5)
        {
            return;
        }

        _suppressionRounds = 0;
        _suppressionPauseUntil = now + UnityEngine.Random.Range(2.1f, 3.9f);
        ResetSuppressing();
        Bot.OnTacticalManeuver("W07", "suppression burst paused");
    }

    private float _suppressTime;

    public void CheckAddSuppression(Enemy enemy, float distance, float amount = -1)
    {
        if (!_settings.SUPP_TOGGLE)
        {
            return;
        }

        float resistance = getResistance();
        if (resistance >= 1)
        {
            return;
        }

        if (amount <= 0)
        {
            amount = getSuppNum(enemy);
        }

        float scaledSupNum = scaleSuppDist(amount * _settings.SUPP_AMOUNT_MULTI, distance);
        if (scaledSupNum <= 0)
        {
            return;
        }

        LastSuppressByEnemy = enemy;
        float resistedAmount = calcResistance(scaledSupNum, resistance);
        clampAndUpdateSuppression(resistedAmount);
    }

    private static float scaleSuppDist(float suppNum, float distance)
    {
        MindSettings settings = GlobalSettingsClass.Instance.Mind;
        if (distance < settings.SUPP_DISTANCE_AMP_DIST)
        {
            return suppNum * settings.SUPP_DISTANCE_AMP_AMOUNT;
        }

        float max = settings.SUPP_DISTANCE_SCALE_END;
        float min = settings.SUPP_DISTANCE_SCALE_START;
        float ratio = (distance - min) / (max - min);
        return Mathf.Lerp(suppNum, 0f, ratio);
    }

    private float getResistance()
    {
        var mindSettings = Bot.Info.FileSettings.Mind;
        if (mindSettings == null)
        {
            return 1f;
        }

        var persSettings = Bot.Info.PersonalitySettings.General;
        if (persSettings == null)
        {
            return Mathf.Clamp01(mindSettings.SuppressionResistance);
        }

        return Mathf
            .Lerp(Mathf.Clamp01(mindSettings.SuppressionResistance), Mathf.Clamp01(persSettings.SuppressionResistance), 0.5f)
            .Round100();
    }

    private float getSuppNum(Enemy enemy)
    {
        const float defaultNum = 2f;

        WeaponInfo weapon = enemy.EnemyPlayerComponent.Equipment.CurrentWeaponInfo;
        if (weapon == null)
        {
#if DEBUG
            if (SAINPlugin.DebugMode)
            {
                Logger.LogWarning($"Could not find Weapon to check suppression amount!");
            }
#endif
            return defaultNum;
        }

        if (GlobalSettings.Mind.SUPP_AMOUNTS.TryGetValue(weapon.AmmoCaliber, out float result))
        {
            return result;
        }
#if DEBUG
        if (SAINPlugin.DebugMode)
        {
            Logger.LogWarning($"Could not find [{weapon.AmmoCaliber}] to check suppression amount!");
        }
#endif

        if (GlobalSettings.Mind.SUPP_AMOUNTS.TryGetValue(Calibers.Default, out result))
        {
            return result;
        }
#if DEBUG
        if (SAINPlugin.DebugMode)
        {
            Logger.LogWarning($"Could not find Default Caliber Value to check suppression amount!");
        }
#endif
        return defaultNum;
    }

    private void checkState()
    {
        if (_tickTime < Time.time)
        {
            _tickTime = Time.time + _settings.SUP_CHECK_FREQ;

            if (SuppressionNumber <= 0)
            {
                if (CurrentState != ESuppressionState.None)
                {
                    applyNewState(ESuppressionState.None, null);
                }

                return;
            }

            ESuppressionState newState = SuppressionHelpers.FindActiveState(SuppressionNumber, out SuppressionConfig config);
            if (CurrentState == newState)
            {
                return;
            }

            applyNewState(newState, config);
        }
    }

    private void decaySuppression()
    {
        if (SuppressionNumber > 0 && _decayTime < Time.time)
        {
            _decayTime = Time.time + _settings.SUP_DECAY_FREQ;
            clampAndUpdateSuppression(-_settings.SUP_DECAY_AMOUNT);
        }
    }

    private void clampAndUpdateSuppression(float addAmount)
    {
        SuppressionNumber = Mathf.Clamp(SuppressionNumber + addAmount, 0f, _settings.SUPP_MAX_NUM);
    }

    private void applyNewState(ESuppressionState newState, SuppressionConfig config)
    {
        LastState = CurrentState;
        CurrentState = newState;
        clearModifiers();

        if (newState == ESuppressionState.None || config == null)
        {
            return;
        }

        _temporaryStatModifiers = createMods(config);
        BotOwner?.Settings?.Current?.Apply(_temporaryStatModifiers.Modifiers);
        OnSuppressionStateChanged?.Invoke(newState);
    }

    private void clearModifiers()
    {
        if (_temporaryStatModifiers != null)
        {
            if (_temporaryStatModifiers.Modifiers.IsApplyed)
            {
                BotOwner.Settings.Current.Dismiss(_temporaryStatModifiers.Modifiers);
            }

            _temporaryStatModifiers = null;
        }
    }

    private static TemporaryStatModifiers createMods(SuppressionConfig config)
    {
        float multiplier = Mathf.Clamp(GlobalSettingsClass.Instance.Mind.SUPP_STRENGTH_MULTI, 0.01f, 100f);
        return new TemporaryStatModifiers(
            (config.PrecisionSpeedCoef * multiplier).Round100(),
            (config.AccuracySpeedCoef * multiplier).Round100(),
            (config.GainSightCoef * multiplier).Round100(),
            (config.ScatteringCoef * multiplier).Round100(),
            (config.ScatteringCoef * multiplier).Round100(),
            config.VisibleDistCoef,
            config.HearingDistCoef
        );
    }

    private static float calcResistance(float value, float resistance)
    {
        if (value == 1f)
        {
            return 1f;
        }

        resistance = Mathf.Clamp01(resistance);
        return Mathf.Lerp(value, 0f, resistance);
    }

    private void EnemyRemoved(string profileId, Enemy enemy)
    {
        if (_foliageCue == enemy)
        {
            _foliageCue = null;
        }
        if (LastSuppressByEnemy == enemy)
        {
            LastSuppressByEnemy = null;
            ResetSuppressing();
        }
        else if (_firingAtSound && EnemyBeingSuppressed == enemy)
        {
            ResetSuppressing();
        }
    }

    private MindSettings _settings
    {
        get { return GlobalSettings.Mind; }
    }

    private float _decayTime;
    private float _tickTime;
    private TemporaryStatModifiers _temporaryStatModifiers;
}
