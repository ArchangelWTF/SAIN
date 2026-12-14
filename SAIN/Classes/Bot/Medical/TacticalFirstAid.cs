using System;
using System.Collections.Generic;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using SAIN.Components;

namespace SAIN.SAINComponent.Classes;

internal sealed class TacticalFirstAid
{
    private static readonly EquipmentSlot[] Carried = { EquipmentSlot.Pockets, EquipmentSlot.TacticalVest,
        EquipmentSlot.Backpack, EquipmentSlot.SecuredContainer, EquipmentSlot.ArmBand };
    private static readonly EquipmentSlot[] Secure = { EquipmentSlot.SecuredContainer };
    private readonly List<Meds> items = new();
    internal int CountCarried(BotComponent bot)
    {
        try { bot.Player.InventoryController.GetAcceptableItemsNonAlloc<Meds>(Carried,items); return items.Count; }
        finally { items.Clear(); }
    }
    internal static bool Scoped(BotComponent bot) => bot != null && TacticalRoleScope.Supports(bot) &&
        SAINPlugin.LoadedPreset.GlobalSettings.General.UseTacticalFirstAid && TacticalIntegration.Allows(bot);

    private Meds attempted;
    private EBodyPart limb;
    private double hpBefore, resourceBefore;
    private int effectsBefore;
    private float retryAfter;
    internal bool Pending { get; private set; }

    private static int Effects(BotComponent bot, EBodyPart part)
    {
        var health = bot.Player.HealthController;
        return (health.FindActiveEffect<IFracture>(part) != null ? 1 : 0) |
            (health.FindActiveEffect<ILightBleeding>(part) != null ? 2 : 0) |
            (health.FindActiveEffect<IHeavyBleeding>(part) != null ? 4 : 0);
    }

    internal void Begin(BotComponent bot, Meds med, EBodyPart part)
    {
        attempted = med;
        limb = part;
        hpBefore = bot.Player.HealthController.GetBodyPartHealth(part, false).Current;
        effectsBefore = Effects(bot, part);
        resourceBefore = med.MedKitComponent?.HpResource ?? med.StackObjectsCount;
        Pending = true;
    }

    internal bool Finish(BotComponent bot, float now)
    {
        Pending = false;
        double hp = bot.Player.HealthController.GetBodyPartHealth(limb, false).Current;
        int effects = Effects(bot, limb);
        double remaining = attempted.MedKitComponent?.HpResource ?? attempted.StackObjectsCount;
        bool useful = hp > hpBefore || (effectsBefore & ~effects) != 0;
        retryAfter = useful ? 0f : now + 12f;
        bot.DiagnosticJournal?.Detail(bot, "H01", "first-aid-result", new
        {
            part = limb.ToString(), hpBefore, hp, effectsBefore, effects,
            spent = resourceBefore - remaining, useful
        });
        if (useful) attempted = null;
        return useful;
    }

    internal bool Blocked(BotComponent bot, Meds med, EBodyPart part, float now)
    {
        if (Pending || now >= retryAfter || part != limb || !ReferenceEquals(med, attempted)) return false;
        int effects = Effects(bot, part);
        return (effects & 6) == 0 && effects == effectsBefore &&
            bot.Player.HealthController.GetBodyPartHealth(part, false).Current == hpBefore;
    }

    internal bool Ready(BotComponent bot, float now)
    {
        var first = bot.BotOwner.Medecine?.FirstAid;
        if (first == null) return false;
        bool native = first.ShallStartUse();
        if (!Scoped(bot)) return native;
        if (!native) return TryFracture(bot, true, now);
        if (first._bodyPartToHeal is not EBodyPart part || first.CurUsingMeds is not Meds selected)
            return native;
        if (!first.IsBleeding)
            return !Blocked(bot, selected, part, now) && Useful(bot, selected, part) || TryFracture(bot, true, now);
        var health = bot.Player.HealthController;
        var effect = health.FindActiveEffect<IHeavyBleeding>(part) != null ? EDamageEffectType.HeavyBleeding : EDamageEffectType.LightBleeding;
        if (effect == EDamageEffectType.LightBleeding && health.FindActiveEffect<ILightBleeding>(part) == null)
            return !Blocked(bot, selected, part, now) && Useful(bot, selected, part);
        var hp = health.GetBodyPartHealth(part,false);
        float deficit = health.IsBodyPartDestroyed(part) ? 0f : Math.Max(0f,hp.Maximum-hp.Current);
        int Rank(Meds med)
        {
            if (med is Stimulator || med.HealthEffectsComponent?.DamageEffects.TryGetValue(effect,out var spec) != true ||
                !health.CanApplyItem(med,part)) return 0;
            var kit = med.MedKitComponent;
            if (kit == null) return 2;
            if (kit.HpResource < spec.Cost) return 0;
            return kit.HpResource - Math.Min(deficit,Math.Max(0f,kit.HpResourceRate)) >= spec.Cost ? 2 : 1;
        }
        int best = Rank(selected);
        if (best == 2) return true;
        try
        {
            var allowed = bot.BotOwner.Settings.FileSettings.Mind.MEDS_ONLY_SAFE_CONTAINER ? Secure : Carried;
            bot.Player.InventoryController.GetAcceptableItemsNonAlloc<Meds>(allowed,items);
            foreach (var med in items)
            {
                int rank = Rank(med);
                if (rank <= best) continue;
                first.CurUsingMeds = med;
                best = rank;
                if (best == 2) break;
            }
            return best > 0;
        }
        finally { items.Clear(); }
    }

    internal bool TryFracture(BotComponent bot, bool select, float now)
    {
        var first = bot.BotOwner.Medecine.FirstAid;
        if (first == null || bot.BotOwner.Medecine.Using || !first.CanUseByTime() ||
            bot.BotOwner.WeaponManager.Grenades.ThrowindNow || bot.BotOwner.WeaponManager.Reload.Reloading)
            return false;
        var health = bot.Player.HealthController;
        if (health.FindActiveEffect<IFracture>() == null) return false;
        try
        {
            var allowed = bot.BotOwner.Settings.FileSettings.Mind.MEDS_ONLY_SAFE_CONTAINER ? Secure : Carried;
            bot.Player.InventoryController.GetAcceptableItemsNonAlloc<Meds>(allowed, items);
            foreach (var injury in health.FindActiveEffects<IFracture>())
            {
                var part = injury.BodyPart;
                if (health.IsBodyPartDestroyed(part)) continue;
                var hp = health.GetBodyPartHealth(part, false);
                double missing = Math.Max(0, hp.Maximum - hp.Current);
                foreach (var med in items)
                {
                    if (med is Stimulator || med.HealthEffectsComponent?.DamageEffects.TryGetValue(
                            EDamageEffectType.Fracture, out var treatment) != true ||
                        med.MedKitComponent is { } kit && kit.HpResource -
                            Math.Min(missing, Math.Max(0, kit.HpResourceRate)) < treatment.Cost ||
                        !health.CanApplyItem(med, part) || Blocked(bot, med, part, now)) continue;
                    if (select)
                    {
                        first.CurUsingMeds = med;
                        first._bodyPartToHeal = part;
                    }
                    return true;
                }
            }
            return false;
        }
        finally { items.Clear(); }
    }

    internal static bool Useful(BotComponent bot,Meds med,EBodyPart part)
    {
        var health = bot.Player.HealthController;
        bool Treats(EDamageEffectType type) => med.HealthEffectsComponent?.DamageEffects.TryGetValue(type,out var spec) == true &&
            (med.MedKitComponent == null || med.MedKitComponent.HpResource >= spec.Cost);
        var hp = health.GetBodyPartHealth(part,false);
        var fraction = hp.Normalized;
        return med.MedKitComponent?.HpResource > 0 && med.MedKitComponent.HpResourceRate > 0 && !health.IsBodyPartDestroyed(part) && fraction < 1f &&
            (fraction < bot.BotOwner.Settings.FileSettings.Mind.PART_PERCENT_TO_HEAL ||
             part is EBodyPart.Head or EBodyPart.Chest && fraction <= .25f) ||
            Treats(EDamageEffectType.HeavyBleeding) && health.FindActiveEffect<IHeavyBleeding>(part) != null ||
            Treats(EDamageEffectType.LightBleeding) && health.FindActiveEffect<ILightBleeding>(part) != null ||
            Treats(EDamageEffectType.Fracture) && health.FindActiveEffect<IFracture>(part) != null &&
                !health.IsBodyPartDestroyed(part) && (med.MedKitComponent is not { } kit ||
                kit.HpResource - Math.Min(Math.Max(0, hp.Maximum - hp.Current), Math.Max(0, kit.HpResourceRate))
                    >= med.HealthEffectsComponent.DamageEffects[EDamageEffectType.Fracture].Cost);
    }
}
