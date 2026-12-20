using System.Diagnostics;
using System.Text;
using EFT;
using EFT.InventoryLogic;
using SAIN.Components;
using SAIN.SAINComponent.Classes.Decision;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.Info;

public partial class BotWeaponInfoClass
{
    private Weapon _lastObservedRifle;
    private float _lastInspectedShot = float.NegativeInfinity;
    private float _nextBlockedRecord;
    private bool _reportedRetainedRifle;

    internal void ReportRetainedRifle(Weapon held, Weapon other, string reason)
    {
        if (!_reportedRetainedRifle)
        {
            _reportedRetainedRifle = true;
            Logger.LogInfo(
                $"Kept {held.ShortName} for {Bot.Player.Profile.Nickname} ({Bot.ProfileId}), skipped {other.ShortName} ({reason})."
            );
        }

        if (GameWorldComponent.Instance?.TacticalJournal.Recording != true || Time.time < _nextBlockedRecord)
        {
            return;
        }

        _nextBlockedRecord = Time.time + 5f;
        RecordRifle("blocked", reason + " held=" + Describe(held) + " target=" + Describe(other));
    }

    internal void RecordAcceptedRifleDraw(EquipmentSlot slot)
    {
        var equipment = Bot.Player.Inventory?.Equipment;
        if (equipment?.GetSlot(slot)?.ContainedItem is not Weapon target || !HasAlternative(equipment, target))
        {
            return;
        }

        string detail = slot + " target=" + Describe(target);
        RecordRifle("accepted", detail);
    }

    private void ObserveRifleInHands()
    {
        var shot = PlayerComponent.TimeLastShot;
        bool newShot = shot != _lastInspectedShot;
        _lastInspectedShot = shot;
        if (Bot.Player.HandsController is not Player.FirearmController gun)
        {
            _lastObservedRifle = null;
            return;
        }

        if (gun.Item is not Weapon held)
            return;

        if (newShot && held.ReloadMode == Weapon.EReloadMode.ExternalMagazine && ReloadMagazineGain.Loaded(held) <= 1
            && Bot.Player.InventoryController is { } inventory && Bot.Player.Inventory?.Equipment is { } gear)
        {
            var other = gear.GetSlot(EquipmentSlot.FirstPrimaryWeapon)?.ContainedItem == held
                ? gear.GetSlot(EquipmentSlot.SecondPrimaryWeapon)?.ContainedItem as Weapon
                : gear.GetSlot(EquipmentSlot.SecondPrimaryWeapon)?.ContainedItem == held
                    ? gear.GetSlot(EquipmentSlot.FirstPrimaryWeapon)?.ContainedItem as Weapon
                    : null;
            if (other != null)
            {
                var reader = new ReturnInventoryRead();
                RecordRifle("low-ammo", $"held={Describe(held)} heldSpares={LastRoundReserve.DescribeSpares(held, inventory, reader)} "
                    + $"reserve={Describe(other)} reserveSpares={LastRoundReserve.DescribeSpares(other, inventory, reader)} units=feedable/total");
            }
        }

        if (held == _lastObservedRifle || BotOwner.WeaponManager?.Selector?.IsWeaponReady != true)
        {
            return;
        }

        _lastObservedRifle = held;
        var equipment = Bot.Player.Inventory?.Equipment;
        if (equipment == null || !HasAlternative(equipment, held))
        {
            return;
        }

        EquipmentSlot slot;
        if (equipment.GetSlot(EquipmentSlot.FirstPrimaryWeapon)?.ContainedItem == held)
        {
            slot = EquipmentSlot.FirstPrimaryWeapon;
        }
        else if (equipment.GetSlot(EquipmentSlot.SecondPrimaryWeapon)?.ContainedItem == held)
        {
            slot = EquipmentSlot.SecondPrimaryWeapon;
        }
        else if (equipment.GetSlot(EquipmentSlot.Holster)?.ContainedItem == held)
        {
            slot = EquipmentSlot.Holster;
        }
        else
        {
            return;
        }

        RecordRifle("in-hands", slot + " held=" + Describe(held));
    }

    private static bool HasAlternative(InventoryEquipment equipment, Weapon current)
    {
        return equipment.GetSlot(EquipmentSlot.FirstPrimaryWeapon)?.ContainedItem is Weapon first && first != current
            || equipment.GetSlot(EquipmentSlot.SecondPrimaryWeapon)?.ContainedItem is Weapon second && second != current
            || equipment.GetSlot(EquipmentSlot.Holster)?.ContainedItem is Weapon pistol && pistol != current;
    }

    private static string Describe(Weapon weapon)
    {
        return $"{weapon.ShortName}/{weapon.Id}/{ReloadMagazineGain.Loaded(weapon)}rd";
    }

    private void RecordRifle(string stage, string detail)
    {
        GameWorldComponent.Instance?.TacticalJournal.Record(
            Bot,
            "rifle-switch",
            stage,
            $"{detail} layer={Bot.ActiveLayer} decision={Bot.Decision.CurrentSelfDecision} medical={BotOwner.Medecine.Using}"
        );
    }
}
