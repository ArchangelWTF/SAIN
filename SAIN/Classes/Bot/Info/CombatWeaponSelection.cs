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
    private readonly ReturnInventoryRead inventoryRead = new();
    private Weapon expected, lastDraw;
    private string feature;
    private float sampleAt, retryAt, drewAt, lastPressure = -100f, requestedAt;

    internal void Update(BotComponent bot, TacticalLoadoutSettings cfg)
    {
        float now = Time.time;
        if (now < sampleAt) return;
        sampleAt = now + .25f;
        var manager = bot.BotOwner.WeaponManager;
        var selector = manager?.Selector;
        if (cfg?.TacticalWeaponSwitch != true || !TacticalRoleScope.Supports(bot) || !TacticalIntegration.Allows(bot))
        {
            expected = lastDraw = null;
            return;
        }
        var firearm = bot.Player.HandsController as Player.FirearmController;
        var held = firearm?.Item as Weapon;
        if (expected != null)
        {
            if (held == expected && selector?.IsWeaponReady == true)
            {
                lastDraw = held;
                drewAt = now;
                Report(bot, "ready", expected);
                expected = null;
            }
            else if (now - requestedAt >= 4f)
            {
                Report(bot, "draw timed out", expected);
                expected = null;
            }
            return;
        }
        if (held == null || selector?.IsWeaponReady != true || manager.Reload?.Reloading != false ||
            firearm.IsInReloadOperation() || bot.BotOwner.Medecine.Using || manager.Grenades.ThrowindNow) return;
        var enemy = bot.GoalEnemy;
        bool seen = enemy?.IsVisible == true || enemy?.Seen == true && enemy.TimeSinceSeen < 1.5f;
        bool close = seen && enemy.RealDistance <= 30f;
        if (close || bot.BotOwner.Memory.IsUnderFire) lastPressure = now;
        if (now < retryAt || held == lastDraw && now - drewAt < 3f) return;

        var equipment = bot.Player.Inventory?.Equipment;
        if (equipment == null) return;
        Weapon Slot(EquipmentSlot slot) => equipment.GetSlot(slot)?.ContainedItem as Weapon;
        var mainSlot = selector._mainWeapon == EquipmentSlot.SecondPrimaryWeapon ? EquipmentSlot.SecondPrimaryWeapon : EquipmentSlot.FirstPrimaryWeapon;
        var otherSlot = mainSlot == EquipmentSlot.FirstPrimaryWeapon ? EquipmentSlot.SecondPrimaryWeapon : EquipmentSlot.FirstPrimaryWeapon;
        var main = Slot(mainSlot);
        var other = Slot(otherSlot);
        var pistol = Slot(EquipmentSlot.Holster);
        int rounds = Loaded(held);
        int capacity = Math.Max(1, held.GetCurrentMagazine()?.MaxCount ?? held.Chambers.Length);
        if (held == pistol)
        {
            if ((rounds == 0 || !close && now - lastPressure >= 6f) && now - drewAt >= 3f)
            {
                using var supply = inventoryRead.Begin();
                if (Usable(main) && IndoorRifleSupply.Enough(main,bot.Player.InventoryController,supply,1,true))
                    Draw(bot,main,mainSlot,"W03",now);
                else if (Usable(other) && IndoorRifleSupply.Enough(other,bot.Player.InventoryController,supply,1,true))
                    Draw(bot,other,otherSlot,"W03",now);
            }
            return;
        }
        if (held != main && held != other) return;
        if (close && Usable(pistol) && Loaded(pistol) > 0 &&
            (rounds == 0 || rounds <= 3 && rounds <= capacity * .1f && enemy.IsVisible && bot.Cover.CoverInUse?.BotInThisCover != true))
        {
            Draw(bot,pistol,EquipmentSlot.Holster,"W02",now);
            return;
        }
        if (!Usable(main) || !Usable(other)) return;
        bool indoors = bot.Player.AIData.EnvironmentId != 0 || bot.Player.Environment == EnvironmentType.Indoor;
        if (indoors && main.BoltAction != other.BoltAction)
        {
            var rifle = main.BoltAction ? other : main;
            if (rifle.WeapClass == "assaultRifle")
            {
                if (held == rifle) return;
                using var supply = inventoryRead.Begin();
                if (IndoorRifleSupply.Enough(rifle,bot.Player.InventoryController,supply))
                    Draw(bot,rifle,rifle == main ? mainSlot : otherSlot,"W05",now);
                return;
            }
        }
        if (held == main && enemy!=null)
        {
            var sight=enemy.KnownPlaces.LastSeenPlace;
            if (!enemy.IsVisible && (sight==null || !enemy.Seen || enemy.TimeSinceSeen>=2f)) return;
            float distance=enemy.IsVisible ? enemy.RealDistance : Vector3.Distance(bot.Position,sight.Position);
            var inventory = bot.PlayerComponent.Equipment;
            var alternate = inventory.GetWeaponInfo(otherSlot);
            var primary = inventory.GetWeaponInfo(mainSlot);
            bool better=alternate?.Weapon==other && primary?.Weapon==main && Loaded(other)>0 &&
                (other.BoltAction || alternate.HasOptic) && !main.BoltAction && !primary.HasOptic;
            if (OutdoorWeaponRange.PreferLong(enemy.IsVisible ? 0f : enemy.TimeSinceSeen,distance,now-lastPressure<1f,better))
                Draw(bot,other,otherSlot,"W05",now);
        }
        else if (held==lastDraw && held==other && feature=="W05" && Loaded(main)>0)
        {
            var position=enemy?.LastKnownPosition;
            float age=position.HasValue ? enemy.TimeSinceLastKnownUpdated : -1f;
            float distance=position.HasValue ? Vector3.Distance(bot.Position,position.Value) : -1f;
            bool otherDistant=false;
            if (age<0f || age>20f)
                foreach (var known in bot.EnemyController.KnownEnemies)
                    if (known!=enemy && known.TimeSinceLastKnownUpdated<=20f && known.LastKnownPosition is { } remembered &&
                        (remembered-bot.Position).sqrMagnitude>=45f*45f) { otherDistant=true; break; }
            if (OutdoorWeaponRange.PreferMain(age,distance,otherDistant,Loaded(other)>0)) Draw(bot,main,mainSlot,"W05",now);
        }
    }

    private static bool Usable(Weapon weapon) => weapon != null && weapon.Repairable.Durability > 0 &&
        weapon.MalfState.State == Weapon.EMalfunctionState.None;

    private static int Loaded(Weapon weapon)
    {
        int rounds = weapon.GetCurrentMagazine() is { } magazine ? ReloadMagazineGain.Feedable(weapon,magazine) : 0;
        foreach (var chamber in weapon.Chambers)
            if (chamber.ContainedItem is Ammo { IsUsed: false } round && chamber.CanAccept(round)) rounds++;
        return rounds;
    }

    private void Draw(BotComponent bot, Weapon target, EquipmentSlot slot, string key, float now)
    {
        feature = key;
        retryAt = now + 3f;
        requestedAt = now;
        Report(bot,"requested",target);
        if (bot.BotOwner.WeaponManager.Selector.TryChangeToSlot(slot,true)) expected = target;
        else Report(bot,"declined",target);
    }

    private void Report(BotComponent bot, string phase, Weapon target)
    {
        GameWorldComponent.Instance?.TacticalJournal.Record(bot,"weapon",phase,target.Id.ToString());
        bot.OnTacticalManeuver(feature, phase + " " + target.Id);
    }
}
