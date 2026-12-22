using EFT.InventoryLogic;
using SAIN.Components;
using SAIN.Helpers;
using SAIN.Preset;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.GlobalSettings.Categories;
using SAIN.SAINComponent.Classes.WeaponFunction;
using UnityEngine;
using static EFT.InventoryLogic.Weapon;

namespace SAIN.SAINComponent.Classes.Info;

public partial class BotWeaponInfoClass : BotBase
{
    public float FinalModifier { get; private set; }
    public EWeaponClass EWeaponClass { get; private set; }
    public string Caliber { get; private set; }
    public float SwapToSemiDist { get; private set; } = 50f;
    public float SwapToAutoDist { get; private set; } = 45f;

    public Recoil Recoil { get; private set; }
    public Firerate Firerate { get; private set; }
    public Firemode Firemode { get; private set; }

    public BotWeaponInfoClass(BotComponent bot)
        : base(bot)
    {
        Recoil = new Recoil(bot);
        Firerate = new Firerate(this);
        Firemode = new Firemode();
    }

    public override void Init()
    {
        Recoil.Init();
        base.Init();
    }

    protected override void UpdatePresetSettings(SAINPresetClass preset)
    {
        _forceNewCheck = true;
    }

    public override void ManualUpdate()
    {
        CheckStaleReload();
        _selection.Update(Bot, GlobalSettings.General.TacticalLoadout);
        if (SAIN.Components.GameWorldComponent.Instance?.TacticalJournal.Recording == true)
        {
            ObserveRifleInHands();
        }

        checkCalcWeaponInfo();
        Firemode.CheckSwapFireMode(Bot, this);
        Recoil.CalcRecoilDecay();
    }

    internal MagazineRecoveryActionState DiscardedMagazine { get; private set; }

    internal MagazineRecoveryActionState GetMagazineRecovery()
    {
        return DiscardedMagazine ??= new(Bot);
    }

    private readonly ReloadWatchdog _reloadWatchdog = new();
    private readonly MagazineProgress _magazineProgress = new();
    private float _nextReloadCheck;
    private readonly CombatWeaponSelection _selection = new();

    internal Decision.LastRoundReserve Reserve => _selection.Reserve;

    internal bool OwnsDraw(Weapon held, string feature)
    {
        return _selection.OwnsDraw(held, feature);
    }

    internal bool PendingSidearm
    {
        get { return _selection.PendingSidearm; }
    }

    internal bool TryRankedSidearm()
    {
        return _selection.TryRankedSidearm(Bot);
    }

    private void CheckStaleReload()
    {
        if (Time.time < _nextReloadCheck)
        {
            return;
        }

        _nextReloadCheck = Time.time + .5f;
        var gun = Player.HandsController as EFT.Player.FirearmController;
        SingleShotRecovery.Check(Bot, gun, false);
        var reload = BotOwner.WeaponManager?.Reload;
        var cfg = GlobalSettings.General.TacticalLoadout;
        bool flagged = reload?.Reloading == true && cfg?.RecoverStaleReload == true;
        // A regular Scav can keep retreating after EFT has finished reloading.
        // Observe idle hands only. Never fast-forward a Scav's native operation.
        bool scavRetreat =
            flagged
            && Bot.Info.Profile.WildSpawnType == EFT.WildSpawnType.assault
            && !Bot.Info.Profile.IsPlayerScav
            && Bot.SAINLayersActive
            && Bot.Decision.CurrentCombatDecision == ECombatDecision.Retreat
            && Bot.Decision.CurrentSelfDecision == ESelfActionType.None
            && Bot.Decision.CurrentSquadDecision == ESquadDecision.None
            && BotOwner.WeaponManager.Selector?.IsChanging == false;
        bool watching = flagged && (scavRetreat || TacticalRoleScope.Supports(Bot)) && TacticalIntegration.Allows(Bot);
        bool nativeReload = watching && gun?.IsInReloadOperation() == true;
        var held = gun?.Item;
        bool canObserve =
            watching
            && held != null
            && held == BotOwner.WeaponManager.CurrentWeapon
            && !BotOwner.Medecine.Using
            && !gun.Destroyed
            && !gun.IsInventoryOpen()
            && !gun.IsInRemoveOperation();
        var operation = canObserve && !scavRetreat && nativeReload && held.ReloadMode == Weapon.EReloadMode.ExternalMagazine
            ? gun.CurrentOperation
            : null;
        var mag = operation != null ? held.GetCurrentMagazine() : null;
        if (_magazineProgress.Stalled(Time.timeAsDouble, operation, mag, mag?.Count ?? -1, operation != null ? (int)operation.State : -1))
        {
            gun.FastForwardCurrentState();
            return;
        }

        bool idle =
            canObserve
            && gun.CurrentOperation is EFT.Player.FirearmController.Idling
            && !gun.IsHandsProcessing()
            && !gun.IsInInteractionStrictCheck();
        if (_reloadWatchdog.IsStale(Time.timeAsDouble, idle, nativeReload, cfg?.StaleReloadSeconds ?? 6f, scavRetreat ? held : null))
        {
            reload.Reloading = false;
            if (scavRetreat)
            {
                GameWorldComponent.Instance?.TacticalJournal.Record(Bot, "scav-retreat", "cleared-stale-reload");
            }
        }
    }

    public void checkCalcWeaponInfo()
    {
        if (_nextCheckWeapTime < Time.time || _forceNewCheck)
        {
            Weapon currentWeapon = CurrentWeapon;
            if (currentWeapon != null)
            {
                _nextCheckWeapTime = Time.time + _checkWeapFreq;
                if (_forceNewCheck || _nextRecalcTime < Time.time || _lastCheckedWeapon == null || _lastCheckedWeapon != currentWeapon)
                {
                    if (_forceNewCheck)
                    {
                        _forceNewCheck = false;
                    }

                    _nextRecalcTime = Time.time + _recalcFreq;
                    _lastCheckedWeapon = currentWeapon;
                    calculateCurrentWeapon(currentWeapon);
                }
            }
        }
    }

    private void calculateCurrentWeapon(Weapon weapon)
    {
        EWeaponClass = EnumValues.ParseWeaponClass(weapon.Template.weapClass);
        Caliber = weapon.CurrentAmmoTemplate.Caliber;
        calculateShootModifier();
        SwapToSemiDist = getWeaponSwapToSemiDist(Caliber, EWeaponClass);
        SwapToAutoDist = getWeaponSwapToFullAutoDist(Caliber, EWeaponClass);
    }

    private static float getAmmoShootability(string caliber)
    {
        if (_shootSettings.AmmoCaliberShootability.TryGetValue(caliber, out var ammo))
        {
            return ammo;
        }

        return 0.5f;
    }

    private static float getWeaponShootability(EWeaponClass weaponClass)
    {
        if (_shootSettings.WeaponClassShootability.TryGetValue(weaponClass, out var weap))
        {
            return weap;
        }

        return 0.5f;
    }

    private static float getWeaponSwapToSemiDist(string caliber, EWeaponClass weaponClass)
    {
        if (_shootSettings.AmmoCaliberFullAutoMaxDistances.TryGetValue(caliber, out var caliberDist))
        {
            return caliberDist;
        }

        return 55f;
    }

    private static float getWeaponSwapToFullAutoDist(string caliber, EWeaponClass weaponClass)
    {
        return getWeaponSwapToSemiDist(caliber, weaponClass) * 0.85f;
    }

    private void calculateShootModifier()
    {
        var weapInfo = Bot.Info.WeaponInfo;

        float AmmoCaliberModifier = getAmmoShootability(Caliber).Scale0to1(_shootSettings.AmmoCaliberScaling).Round100();

        float WeaponClassModifier = getWeaponShootability(EWeaponClass).Scale0to1(_shootSettings.WeaponClassScaling).Round100();

        float ProficiencyModifier = Bot
            .Info.FileSettings.Mind.WeaponProficiency.Scale0to1(_shootSettings.WeaponProficiencyScaling)
            .Round100();

        var weapon = weapInfo.CurrentWeapon;
        float ErgoModifier = Mathf.Clamp(1f - weapon.ErgonomicsTotal / 100f, 0.01f, 1f).Scale0to1(_shootSettings.ErgoScaling).Round100();

        float RecoilModifier = ((weapon.RecoilTotal / weapon.RecoilBase) + (weapon.CurrentAmmoTemplate.ammoRec / 200f))
            .Scale0to1(_shootSettings.RecoilScaling)
            .Round100();

        float DifficultyModifier = Bot.Info.Profile.DifficultyModifier.Scale0to1(_shootSettings.DifficultyScaling).Round100();

        FinalModifier = (
            WeaponClassModifier * RecoilModifier * ErgoModifier * AmmoCaliberModifier * ProficiencyModifier / DifficultyModifier
        ).Round100();
    }

    public override void Dispose()
    {
        DiscardedMagazine?.Dispose();
        Recoil.Dispose();
        base.Dispose();
    }

    public float EffectiveWeaponDistance
    {
        get
        {
            if (Caliber == Calibers.Caliber9x39)
            {
                return 125f;
            }

            if (GlobalSettings.Shoot.EngagementDistance.TryGetValue(EWeaponClass, out float engagementDist))
            {
                return engagementDist;
            }

            return 125f;
        }
    }

    public bool IsFireModeSet(EFireMode mode)
    {
        return SelectedFireMode == mode;
    }

    public bool HasFireMode(EFireMode fireMode)
    {
        var modes = CurrentWeapon?.WeapFireType;
        if (modes == null)
        {
            return false;
        }

        return System.Array.IndexOf(modes, fireMode) >= 0;
    }

    public EFireMode SelectedFireMode
    {
        get
        {
            if (CurrentWeapon != null)
            {
                return CurrentWeapon.SelectedFireMode;
            }

            return EFireMode.fullauto;
        }
    }

    public Weapon CurrentWeapon
    {
        get { return BotOwner?.WeaponManager?.CurrentWeapon; }
    }

    private Weapon _lastCheckedWeapon;
    private float _nextRecalcTime;
    private const float _recalcFreq = 10f;
    private float _nextCheckWeapTime;
    private const float _checkWeapFreq = 1f;
    private bool _forceNewCheck = false;

    private static ShootSettings _shootSettings
    {
        get { return SAINPlugin.LoadedPreset.GlobalSettings.Shoot; }
    }
}
