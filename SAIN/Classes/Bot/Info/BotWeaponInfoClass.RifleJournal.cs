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
    private float _nextFirstCaller;
    private float _nextSecondCaller;
    private float _nextHolsterCaller;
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
        // Sample each direction separately so competing callers can be identified without a stack walk per draw.
        ref float next = ref (
            slot == EquipmentSlot.Holster
                ? ref _nextHolsterCaller
                : ref (slot == EquipmentSlot.FirstPrimaryWeapon ? ref _nextFirstCaller : ref _nextSecondCaller)
        );
        if (Bot.DiagnosticJournal != null && Time.time >= next)
        {
            next = Time.time + 10f;
            var stack = new StackTrace(1, false);
            var caller = new StringBuilder();
            for (int i = 0; i < stack.FrameCount && i < 12; i++)
            {
                var method = stack.GetFrame(i)?.GetMethod();
                if (method == null)
                {
                    continue;
                }
                if (caller.Length > 0)
                {
                    caller.Append(" <- ");
                }
                caller.Append(method.DeclaringType?.Name).Append('.').Append(method.Name);
            }
            detail += " caller=" + caller;
        }
        RecordRifle("accepted", detail);
    }

    private void ObserveRifleInHands()
    {
        if (Bot.Player.HandsController is not Player.FirearmController gun)
        {
            _lastObservedRifle = null;
            return;
        }
        if (gun.Item is not Weapon held || held == _lastObservedRifle || BotOwner.WeaponManager?.Selector?.IsWeaponReady != true)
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
