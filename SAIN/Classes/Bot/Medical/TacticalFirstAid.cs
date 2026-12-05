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
    internal static bool Scoped(BotComponent bot) => bot != null && TacticalRoleScope.Supports(bot) &&
        SAINPlugin.LoadedPreset.GlobalSettings.General.UseTacticalFirstAid && TacticalIntegration.Allows(bot);

    internal bool Ready(BotComponent bot)
    {
        var first = bot.BotOwner.Medecine?.FirstAid;
        if (first?.ShallStartUse() != true) return false;
        if (!Scoped(bot) || !first.IsBleeding || first._bodyPartToHeal is not EBodyPart part ||
            first.CurUsingMeds is not Meds selected) return true;
        var health = bot.Player.HealthController;
        var effect = health.FindActiveEffect<IHeavyBleeding>(part) != null ? EDamageEffectType.HeavyBleeding : EDamageEffectType.LightBleeding;
        if (effect == EDamageEffectType.LightBleeding && health.FindActiveEffect<ILightBleeding>(part) == null)
            return Useful(bot,selected,part);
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

    internal static bool Useful(BotComponent bot,Meds med,EBodyPart part)
    {
        var health = bot.Player.HealthController;
        bool Treats(EDamageEffectType type) => med.HealthEffectsComponent?.DamageEffects.TryGetValue(type,out var spec) == true &&
            (med.MedKitComponent == null || med.MedKitComponent.HpResource >= spec.Cost);
        var fraction = health.GetBodyPartHealth(part,false).Normalized;
        return med.MedKitComponent?.HpResourceRate > 0 && !health.IsBodyPartDestroyed(part) && fraction < 1f &&
            (fraction < bot.BotOwner.Settings.FileSettings.Mind.PART_PERCENT_TO_HEAL ||
             part is EBodyPart.Head or EBodyPart.Chest && fraction <= .25f) ||
            Treats(EDamageEffectType.HeavyBleeding) && health.FindActiveEffect<IHeavyBleeding>(part) != null ||
            Treats(EDamageEffectType.LightBleeding) && health.FindActiveEffect<ILightBleeding>(part) != null ||
            Treats(EDamageEffectType.Fracture) && health.FindActiveEffect<IFracture>(part) != null;
    }
}
