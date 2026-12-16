using System;
using EFT;
using EFT.InventoryLogic;
using SAIN.Components;
using SAIN.Preset.Shared.GlobalSettings.Categories;
using SAIN.SAINComponent.Classes.Decision;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.Info;

internal sealed class CombatWeaponSelection
{
    private readonly ReturnInventoryRead _inventoryRead = new();
    private Weapon _expected;
    private Weapon _lastDraw;
    private Weapon _returnSource;
    private EquipmentSlot _returnSlot;
    private int _drawSequence;
    private bool _hadPistol;
    private float _pistolBlockedUntil;
    private string _feature;
    private string _lastDrawFeature;

    internal bool OwnsReturn(Weapon held)
    {
        return _expected != null ? _feature == "W03" && _expected == held : _lastDrawFeature == "W03" && _lastDraw == held;
    }

    internal bool PendingSidearm
    {
        get { return _expected != null && _feature == "W02"; }
    }

    private float _sampleAt;
    private float _retryAt;
    private float _drewAt;
    private float _lastPressure = -100f;
    private float _requestedAt;

    internal void Update(BotComponent bot, TacticalLoadoutSettings cfg)
    {
        float now = Time.time;
        if (now < _sampleAt)
        {
            return;
        }
        _sampleAt = now + .25f;
        var manager = bot.BotOwner.WeaponManager;
        var selector = manager?.Selector;
        if (cfg?.TacticalWeaponSwitch != true || !TacticalRoleScope.Supports(bot) || !TacticalIntegration.Allows(bot))
        {
            _expected = _lastDraw = _returnSource = null;
            _hadPistol = false;
            _pistolBlockedUntil = 0f;
            return;
        }
        var firearm = bot.Player.HandsController as Player.FirearmController;
        var held = firearm?.Item as Weapon;
        if (held != null && selector?.IsWeaponReady == true)
        {
            bool pistolNow = held == bot.Player.Inventory?.Equipment?.GetSlot(EquipmentSlot.Holster)?.ContainedItem;
            if (_hadPistol && !pistolNow)
            {
                _pistolBlockedUntil = now + 5f;
            }
            _hadPistol = pistolNow;
        }
        if (_expected != null)
        {
            bool ready = selector?.IsWeaponReady == true;
            if (_feature == "W03")
            {
                var observation = AcceptedWeaponReturn.Observe(
                    held == _expected,
                    ready,
                    held != null && held != _expected && held != _returnSource,
                    bot.Player.Inventory?.Equipment?.GetSlot(_returnSlot)?.ContainedItem == _expected
                );
                if (observation == ReturnObservation.Pending)
                {
                    return;
                }
                if (observation == ReturnObservation.Superseded)
                {
                    Report(bot, "superseded", _expected);
                    _returnSource = _expected = null;
                    return;
                }
            }
            if (held == _expected && ready)
            {
                _lastDraw = held;
                _lastDrawFeature = _feature;
                _drewAt = now;
                Report(bot, "ready", _expected);
                if (_readyReceipt != null)
                {
                    bot.ReplayExecution(_feature, _readyReceipt);
                }
                _returnSource = _expected = null;
            }
            else if (now - _requestedAt >= 4f)
            {
                Report(bot, "draw timed out", _expected);
                _expected = null;
            }
            return;
        }
        if (
            held == null
            || selector?.IsWeaponReady != true
            || manager.Reload?.Reloading != false
            || firearm.IsInReloadOperation()
            || bot.BotOwner.Medecine.Using
            || manager.Grenades.ThrowindNow
        )
        {
            return;
        }
        if (held != _lastDraw && _lastDrawFeature == "W03")
        {
            _lastDraw = null;
        }
        var enemy = bot.GoalEnemy;
        bool seen = enemy?.IsVisible == true || enemy?.Seen == true && enemy.TimeSinceSeen < 1.5f;
        bool close = seen && enemy.RealDistance <= 30f;
        if (close || bot.BotOwner.Memory.IsUnderFire)
        {
            _lastPressure = now;
        }
        if (now < _retryAt || held == _lastDraw && now - _drewAt < 3f)
        {
            return;
        }

        var equipment = bot.Player.Inventory?.Equipment;
        if (equipment == null)
        {
            return;
        }

        Weapon Slot(EquipmentSlot slot)
        {
            return equipment.GetSlot(slot)?.ContainedItem as Weapon;
        }

        var mainSlot =
            selector._mainWeapon == EquipmentSlot.SecondPrimaryWeapon
                ? EquipmentSlot.SecondPrimaryWeapon
                : EquipmentSlot.FirstPrimaryWeapon;
        var otherSlot = mainSlot == EquipmentSlot.FirstPrimaryWeapon ? EquipmentSlot.SecondPrimaryWeapon : EquipmentSlot.FirstPrimaryWeapon;
        var main = Slot(mainSlot);
        var other = Slot(otherSlot);
        var pistol = Slot(EquipmentSlot.Holster);
        int rounds = ReloadMagazineGain.Loaded(held);
        int capacity = Math.Max(1, held.GetCurrentMagazine()?.MaxCount ?? held.Chambers.Length);
        var journal = bot.DiagnosticJournal;
        if (journal?.Sample(bot.ProfileId, "W05") == true)
        {
            journal.Detail(
                bot,
                "W05",
                "evaluated",
                new
                {
                    held = held.Id.ToString(),
                    rounds,
                    capacity,
                    main = main?.Id.ToString(),
                    other = other?.Id.ToString(),
                    pistol = pistol?.Id.ToString(),
                    seen,
                    close,
                    distance = enemy?.RealDistance,
                    indoor = bot.Memory.Location.IsIndoors,
                    secondsSinceDraw = now - _drewAt,
                },
                enemy?.EnemyProfileId
            );
        }
        // An empty slot must not strand the bot in retreat when a usable primary is available.
        if (rounds == 0 && held != pistol && (held == main || held == other))
        {
            Weapon backup = held == main ? other : main;
            if (Usable(backup) && ReloadMagazineGain.Loaded(backup) > 0)
            {
                Draw(bot, backup, held == main ? otherSlot : mainSlot, "W03", now);
                return;
            }
        }
        if (held == pistol)
        {
            bool far = enemy != null && enemy.RealDistance > 45f;
            bool incoming =
                enemy?.Status.ShotAtMe == true && enemy.Status.TimeLastShotAtMe > 0f && now - enemy.Status.TimeLastShotAtMe < 6f;
            bool calm = enemy == null || !enemy.IsVisible && (!enemy.Seen || enemy.TimeSinceSeen > 6f) && !incoming;
            if ((rounds == 0 || held == _lastDraw && _lastDrawFeature == "W02" && (far || calm)) && now - _drewAt >= 3f)
            {
                using var supply = _inventoryRead.Begin();
                if (Usable(main) && IndoorRifleSupply.Enough(main, bot.Player.InventoryController, supply, 1, true))
                {
                    Draw(bot, main, mainSlot, "W03", now);
                }
                else if (Usable(other) && IndoorRifleSupply.Enough(other, bot.Player.InventoryController, supply, 1, true))
                {
                    Draw(bot, other, otherSlot, "W03", now);
                }
            }
            return;
        }
        if (held != main && held != other)
        {
            return;
        }
        if (
            (!cfg.UseReloadTiming || enemy?.IsVisible != true)
            && now >= _pistolBlockedUntil
            && close
            && Usable(pistol)
            && ReloadMagazineGain.Loaded(pistol) > 0
            && (rounds == 0 || rounds <= 3 && rounds <= capacity * .1f && enemy.IsVisible && bot.Cover.CoverInUse?.BotInThisCover != true)
        )
        {
            Draw(bot, pistol, EquipmentSlot.Holster, "W02", now);
            return;
        }
        if (
            seen
            && now - _lastPressure >= 1f
            && MarksmanRules.OutOfRange(enemy.IsScavMarksman, bot.Info.Profile.IsPMC, held.WeapClass, enemy.RealDistance)
        )
        {
            var alternative = held == main ? other : main;
            if (
                alternative != null
                && MarksmanRules.BetterSlot(alternative.WeapClass, Usable(alternative), ReloadMagazineGain.Loaded(alternative))
            )
            {
                Draw(bot, alternative, held == main ? otherSlot : mainSlot, "W05", now);
            }
            return;
        }
        // Do not immediately undo a range change just because the observer is indoors.
        if (
            seen
            && MarksmanRules.OutOfRange(
                enemy.IsScavMarksman,
                bot.Info.Profile.IsPMC,
                (held == main ? other : main)?.WeapClass,
                enemy.RealDistance
            )
        )
        {
            return;
        }
        if (!Usable(main) || !Usable(other))
        {
            return;
        }
        bool indoors = bot.Player.AIData.EnvironmentId != 0 || bot.Player.Environment == EnvironmentType.Indoor;
        if (indoors && main.BoltAction != other.BoltAction)
        {
            var rifle = main.BoltAction ? other : main;
            if (rifle.WeapClass == "assaultRifle")
            {
                if (held == rifle)
                {
                    return;
                }
                using var supply = _inventoryRead.Begin();
                if (IndoorRifleSupply.Enough(rifle, bot.Player.InventoryController, supply))
                {
                    Draw(bot, rifle, rifle == main ? mainSlot : otherSlot, "W05", now);
                }
                return;
            }
        }
        if (held == main && enemy != null)
        {
            var sight = enemy.KnownPlaces.LastSeenPlace;
            if (!enemy.IsVisible && (sight == null || !enemy.Seen || enemy.TimeSinceSeen >= 2f))
            {
                return;
            }
            float distance = enemy.IsVisible ? enemy.RealDistance : Vector3.Distance(bot.Position, sight.Position);
            var inventory = bot.PlayerComponent.Equipment;
            var alternate = inventory.GetWeaponInfo(otherSlot);
            var primary = inventory.GetWeaponInfo(mainSlot);
            bool better =
                alternate?.Weapon == other
                && primary?.Weapon == main
                && ReloadMagazineGain.Loaded(other) > 0
                && (other.BoltAction || alternate.HasOptic)
                && !main.BoltAction
                && !primary.HasOptic;
            if (OutdoorWeaponRange.PreferLong(enemy.IsVisible ? 0f : enemy.TimeSinceSeen, distance, now - _lastPressure < 1f, better))
            {
                Draw(bot, other, otherSlot, "W05", now);
            }
        }
        else if (held == _lastDraw && held == other && _lastDrawFeature == "W05" && ReloadMagazineGain.Loaded(main) > 0)
        {
            var position = enemy?.LastKnownPosition;
            float age = position.HasValue ? enemy.TimeSinceLastKnownUpdated : -1f;
            float distance = position.HasValue ? Vector3.Distance(bot.Position, position.Value) : -1f;
            bool otherDistant = false;
            if (age < 0f || age > 20f)
            {
                foreach (var known in bot.EnemyController.KnownEnemies)
                {
                    if (
                        known != enemy
                        && known.TimeSinceLastKnownUpdated <= 20f
                        && known.LastKnownPosition is { } remembered
                        && (remembered - bot.Position).sqrMagnitude >= 45f * 45f
                    )
                    {
                        otherDistant = true;
                        break;
                    }
                }
            }
            if (OutdoorWeaponRange.PreferMain(age, distance, otherDistant, ReloadMagazineGain.Loaded(other) > 0))
            {
                Draw(bot, main, mainSlot, "W05", now);
            }
        }
    }

    private static bool Usable(Weapon weapon)
    {
        return weapon != null && weapon.Repairable.Durability > 0 && weapon.MalfState.State == Weapon.EMalfunctionState.None;
    }

    internal bool TryRankedSidearm(BotComponent bot)
    {
        float now = Time.time;
        if (
            _expected != null
            || now < _retryAt
            || now < _pistolBlockedUntil
            || bot.Player.HandsController is not Player.FirearmController gun
            || gun.IsInReloadOperation()
            || gun.IsInInteraction()
            || bot.BotOwner.WeaponManager.Selector?.IsWeaponReady != true
            || bot.BotOwner.WeaponManager.Grenades.ThrowindNow
        )
        {
            return false;
        }
        var equipment = bot.Player.Inventory?.Equipment;
        var held = gun.Item;
        if (
            held == null
            || equipment == null
            || held == _lastDraw && now - _drewAt < 3f
            || held != equipment.GetSlot(EquipmentSlot.FirstPrimaryWeapon)?.ContainedItem
                && held != equipment.GetSlot(EquipmentSlot.SecondPrimaryWeapon)?.ContainedItem
        )
        {
            return false;
        }
        var pistol = equipment.GetSlot(EquipmentSlot.Holster)?.ContainedItem as Weapon;
        return Usable(pistol) && ReloadMagazineGain.Loaded(pistol) > 0 && Draw(bot, pistol, EquipmentSlot.Holster, "W02", now);
    }

    private string _readyReceipt;

    private bool Draw(BotComponent bot, Weapon target, EquipmentSlot slot, string key, float now)
    {
        if (RifleReloadCheck.CareHasPriority(bot))
        {
            return false;
        }
        _feature = key;
        var source = bot.Player.HandsController?.Item as Weapon;
        _readyReceipt = key switch
        {
            "W02" when source != null && ReloadMagazineGain.Loaded(source) == 0 => "sidearm ready empty",
            "W02" => "sidearm ready",
            "W03" when source != null && source == bot.Player.Inventory?.Equipment?.GetSlot(EquipmentSlot.Holster)?.ContainedItem =>
                "returned from holster",
            "W03" => "primary ready",
            "W05" => "range weapon ready",
            _ => null,
        };
        _retryAt = now + 3f;
        _requestedAt = now;
        Report(bot, "requested", target);
        var selector = bot.BotOwner.WeaponManager.Selector;
        float priorTimer = selector._nextChangeTime;
        if (key == "W02" || key == "W03")
        {
            selector._nextChangeTime = 0f;
        }
        int sequence = ++_drawSequence;
        _expected = target;
        bool accepted;
        if (key == "W03")
        {
            _returnSource = bot.Player.HandsController?.Item as Weapon;
            _returnSlot = slot;
            accepted = selector.TryChangeToSlot(
                slot,
                true,
                result =>
                {
                    if (result.Succeed || _drawSequence != sequence || _expected != target)
                    {
                        return;
                    }
                    Report(bot, "declined", target);
                    _returnSource = _expected = null;
                    _retryAt = Time.time + 3f;
                }
            );
        }
        else
        {
            accepted = selector.TryChangeToSlot(slot, true);
        }
        if (!accepted)
        {
            if (key == "W03" && selector._nextChangeTime == 0f)
            {
                selector._nextChangeTime = priorTimer;
            }
            _returnSource = _expected = null;
            Report(bot, "declined", target);
            return false;
        }
        return true;
    }

    private void Report(BotComponent bot, string phase, Weapon target)
    {
        GameWorldComponent.Instance?.TacticalJournal.Record(
            bot,
            "weapon",
            phase,
            target.Id.ToString(),
            feature: _feature,
            data: bot.DiagnosticJournal == null
                ? null
                : new
                {
                    template = target.TemplateId.ToString(),
                    target.ShortName,
                    loaded = ReloadMagazineGain.Loaded(target),
                    drawSequence = _drawSequence,
                    held = bot.Player.HandsController?.Item?.Id.ToString(),
                }
        );
        bot.OnTacticalManeuver(_feature, phase + " " + target.Id);
    }
}
