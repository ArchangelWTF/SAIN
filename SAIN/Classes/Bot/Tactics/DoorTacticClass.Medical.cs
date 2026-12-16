using System.Runtime.CompilerServices;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using SAIN.Preset.Shared.Enums;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.Tactics;

public partial class DoorTacticClass
{
    private sealed class MedicalUse(Meds item, bool stim, int door)
    {
        internal readonly Meds Item = item;
        internal readonly bool Stim = stim;
        internal readonly int Door = door;
        internal readonly DoorMedicalReceipt Receipt = new(item.MedKitComponent?.HpResource);
        internal float PreviousEnd;
        internal float OriginalDelay;
        internal float NextReturn;
        internal bool CancelPending;
        internal bool Drawn;
        internal bool DrawFailed;
        internal bool Closed;
    }

    private MedicalUse _medicalUse;
    private static readonly ConditionalWeakTable<Item, DoorMedicalReceipt> _receipts = new();

    private bool HasMedicalPriority()
    {
        return BotOwner.Medecine == null
            || BotOwner.Medecine.FirstAid?.IsBleeding == true
            || Bot.Memory.Health.HealthStatus is ETagStatus.BadlyInjured or ETagStatus.Dying
            || Bot.Decision.CurrentSelfDecision is ESelfActionType.FirstAid or ESelfActionType.Surgery or ESelfActionType.Stims
            || Player.HealthController.FindExistingEffect<IHeavyBleeding>() != null
            || Player.HealthController.FindExistingEffect<ILightBleeding>() != null;
    }

    internal static void ObserveConsumedMedical(Item item)
    {
        if (item != null && _receipts.TryGetValue(item, out var receipt))
        {
            receipt.Observe(null, true);
        }
    }

    private Meds FindMedical(out EBodyPart part)
    {
        part = EBodyPart.Chest;
        if (
            !Settings.FakeHeal
            || !BotOwner.Settings.FileSettings.Mind.CAN_USE_MEDS
            || HasMedicalPriority()
            || BotOwner.Medecine.Using
            || Player.HandsController is IMedsController
        )
        {
            return null;
        }

        var first = BotOwner.Medecine.FirstAid;
        if (
            first?.ShallStartUse() == true
            && !first.IsBleeding
            && first._bodyPartToHeal is EBodyPart injured
            && first.CurUsingMeds is Meds kit
            && Player.HealthController.CanApplyItem(kit, injured)
        )
        {
            part = injured;
            return kit;
        }

        var stims = BotOwner.Medecine.Stimulators;
        return Settings.FakeStimulators && stims?.Using == false && stims.CanUseNow() ? stims._stimulator : null;
    }

    private bool CanFakeHeal()
    {
        return FindMedical(out _) != null;
    }

    private bool StartFakeHeal()
    {
        if (!HasReadyWeapon || FindMedical(out var part) is not Meds item)
        {
            return false;
        }

        var use = new MedicalUse(item, item is Stimulator, _session.Door.Id);
        _medicalUse = use;
        _receipts.Remove(item);
        _receipts.Add(item, use.Receipt);
        if (use.Stim)
        {
            Player.SetInHands(
                item,
                part,
                item.GetRandomAnimationVariant(),
                (Comfort.Common.Callback<IMedsController>)(
                    result =>
                    {
                        if (!ReferenceEquals(_medicalUse, use))
                        {
                            return;
                        }

                        use.Drawn = result.Succeed && result.Value != null;
                        use.DrawFailed = !use.Drawn;
                        if (!use.Drawn)
                        {
                            return;
                        }

                        result.Value.SetOnUsedCallback(_ => use.Receipt.CallbackFinished = true);
                        Record("fakeStim.drawn", doorId: use.Door);
                        if (use.CancelPending)
                        {
                            CancelFakeHeal("drawCallback");
                        }
                    }
                )
            );
        }
        else
        {
            var first = BotOwner.Medecine.FirstAid;
            use.PreviousEnd = first.LastEndTime;
            use.OriginalDelay = first._nextPosibleUseTime;
            first.TryApplyToCurrentPart(callback: () =>
            {
                if (!ReferenceEquals(_medicalUse, use))
                {
                    return;
                }

                use.Receipt.CallbackFinished = true;
                float finishedAt = Time.time;
                // EFT writes LastEndTime and the new delay after invoking this callback.
                BotOwner.AITaskManager.RegisterDelayedTask(
                    BotOwner,
                    .02f,
                    () =>
                    {
                        if (!Alive() || !ReferenceEquals(_medicalUse, use))
                        {
                            return;
                        }

                        use.Receipt.Observe(item.MedKitComponent?.HpResource, false);
                        bool owned = !first.Using && ReferenceEquals(first.CurUsingMeds, item) && first.LastEndTime == finishedAt;
                        var restored = use.Receipt.RestoreDelay(
                            use.OriginalDelay,
                            first._nextPosibleUseTime,
                            finishedAt,
                            BotOwner.Settings.FileSettings.Mind.HEAL_DELAY_SEC,
                            owned,
                            HasMedicalPriority(),
                            true
                        );
                        if (restored.HasValue)
                        {
                            first._nextPosibleUseTime = restored.Value;
                        }
                    }
                );
            });
            if (!first.Using)
            {
                _medicalUse = null;
                Record("fakeHeal.failedToStart", doorId: use.Door);
                return false;
            }
        }

        ObserveHandsWindow((use.Stim ? .8f : FAKE_HEAL_SHOW_TIME) + EMERGENCY_WINDOW_AFTER_FAKE);
        Record(use.Stim ? "fakeStim.started" : "fakeHeal.started", doorId: use.Door);
        return true;
    }

    private void CancelFakeHeal(string reason)
    {
        var use = _medicalUse;
        if (use == null || !Alive() || use.Receipt.HandedOff || use.Closed)
        {
            return;
        }

        use.CancelPending = true;
        use.Receipt.Observe(use.Item.MedKitComponent?.HpResource, false);
        if (use.Receipt.YieldToNativeTreatment(HasMedicalPriority()))
        {
            Record(use.Receipt.Consumed ? "fakeMedical.consumed" : "fakeMedical.yield", doorId: use.Door);
            return;
        }

        if (use.Stim)
        {
            if (use.DrawFailed || !use.Drawn || !ReferenceEquals(Player.HandsController?.Item, use.Item) || Time.time < use.NextReturn)
            {
                return;
            }

            use.NextReturn = Time.time + .2f;
            bool accepted = BotOwner.WeaponManager?.Selector?.TakePrevWeapon() == true;
            use.Receipt.StopRequested |= accepted;
            Record(accepted ? "fakeStim.cancelled" : "fakeStim.cancelRefused", doorId: use.Door);
            return;
        }

        var first = BotOwner.Medecine?.FirstAid;
        if (use.Receipt.StopRequested || first?.Using != true)
        {
            return;
        }

        if (!ReferenceEquals(first.CurUsingMeds, use.Item) || first.LastEndTime != use.PreviousEnd)
        {
            use.Receipt.HandedOff = true;
            Record("fakeMedical.yield", doorId: use.Door);
            return;
        }

        float before = first._nextPosibleUseTime;
        float now = Time.time;
        use.Receipt.StopRequested = true;
        first.StopUse();
        use.Receipt.Observe(use.Item.MedKitComponent?.HpResource, false);
        bool sameUse = !first.Using && ReferenceEquals(first.CurUsingMeds, use.Item);
        var delay = use.Receipt.RestoreDelay(
            before,
            first._nextPosibleUseTime,
            now,
            BotOwner.Settings.FileSettings.Mind.HEAL_DELAY_SEC,
            sameUse,
            HasMedicalPriority()
        );
        if (delay.HasValue)
        {
            first._nextPosibleUseTime = delay.Value;
        }
    }

    private bool FinishMedicalRecovery()
    {
        var use = _medicalUse;
        if (use == null || !HasReadyWeapon || !use.Receipt.StopRequested)
        {
            return false;
        }

        use.Receipt.Observe(use.Item.MedKitComponent?.HpResource, false);
        use.Closed = true;
        Record(use.Receipt.Consumed ? "fakeMedical.consumed" : "fakeMedical.returnedUnspent", doorId: use.Door);
        return true;
    }
}
