using System;
using System.Collections.Generic;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using SAIN.Components;
using SAIN.SAINComponent.Classes.EnemyClasses;

namespace SAIN.SAINComponent.Classes;

internal sealed class TacticalFirstAid
{
    private static readonly EquipmentSlot[] _carried =
    {
        EquipmentSlot.Pockets,
        EquipmentSlot.TacticalVest,
        EquipmentSlot.Backpack,
        EquipmentSlot.SecuredContainer,
        EquipmentSlot.ArmBand,
    };
    private static readonly EquipmentSlot[] _secure = { EquipmentSlot.SecuredContainer };
    private readonly List<Meds> _items = new();

    internal int CountCarried(BotComponent bot)
    {
        try
        {
            bot.Player.InventoryController.GetAcceptableItemsNonAlloc<Meds>(_carried, _items);
            return _items.Count;
        }
        finally
        {
            _items.Clear();
        }
    }

    internal static bool Scoped(BotComponent bot)
    {
        return bot != null
            && TacticalRoleScope.Supports(bot)
            && SAINPlugin.LoadedPreset.GlobalSettings.General.UseTacticalFirstAid
            && TacticalIntegration.Allows(bot);
    }

    private Meds _attempted;
    private EBodyPart _limb;
    private double _hpBefore;
    private double _resourceBefore;
    private int _effectsBefore;
    private float _retryAfter;
    private float _nextThreatCheck;
    internal bool Pending { get; private set; }
    internal bool Interrupted { get; private set; }

    // A close contact can appear before the bot changes its goal, including during recovery.
    internal static Enemy ImmediateThreat(BotComponent bot)
    {
        var enemies = bot.EnemyController;
        if (enemies == null)
        {
            return null;
        }
        var goal = enemies.GoalEnemy;
        if (Immediate(goal))
        {
            return goal;
        }
        foreach (var other in enemies.VisibleEnemies)
        {
            if (other != goal && Immediate(other))
            {
                return other;
            }
        }
        return null;

        bool Immediate(Enemy enemy)
        {
            return enemy is { IsVisible: true, CanShoot: true, RealDistance: > 0f and <= 10f }
                && enemy.CheckValid()
                && TacticalRoleScope.AllowsOpponent(bot, enemy.EnemyPlayer);
        }
    }

    internal bool TryInterrupt(BotComponent bot, float now)
    {
        if (!Pending || Interrupted || now < _nextThreatCheck)
        {
            return false;
        }
        _nextThreatCheck = now + .1f;
        var med = bot.BotOwner.Medecine;
        if (
            med?.FirstAid?.Using != true
            || med.SurgicalKit?.Using == true
            || med.Stimulators?.Using == true
            || bot.Player.HandsController is not Player.MedsController hands
            || !ReferenceEquals(hands.Item, _attempted)
            || hands.CurrentOperation is not { _finished: false }
            || !Scoped(bot)
            || ImmediateThreat(bot) is not { } threat
        )
        {
            return false;
        }

        // Cancel the live operation so EFT clears the queue and runs its normal completion callback.
        // FirstAid.CancelCurrent() alone can return the hands while Medecine.Using stays set.
        Interrupted = true;
        hands.CurrentOperation.Remove();
        bot.DiagnosticJournal?.Detail(
            bot,
            "H01",
            "first-aid-interrupted",
            new { distance = threat.RealDistance, part = _limb.ToString() },
            threat.EnemyProfileId
        );
        return true;
    }

    private static int Effects(BotComponent bot, EBodyPart part)
    {
        var health = bot.Player.HealthController;
        return (health.FindActiveEffect<IFracture>(part) != null ? 1 : 0)
            | (health.FindActiveEffect<ILightBleeding>(part) != null ? 2 : 0)
            | (health.FindActiveEffect<IHeavyBleeding>(part) != null ? 4 : 0);
    }

    [Flags]
    internal enum Wounds
    {
        None = 0,
        Fracture = 1,
        LightBleeding = 2,
        HeavyBleeding = 4,
    }

    internal static string Describe(int mask)
    {
        return ((Wounds)mask).ToString();
    }

    internal void Begin(BotComponent bot, Meds med, EBodyPart part)
    {
        _attempted = med;
        _limb = part;
        _hpBefore = bot.Player.HealthController.GetBodyPartHealth(part, false).Current;
        _effectsBefore = Effects(bot, part);
        _resourceBefore = med.MedKitComponent?.HpResource ?? med.StackObjectsCount;
        _nextThreatCheck = 0f;
        Interrupted = false;
        Pending = true;
    }

    internal bool Finish(BotComponent bot, float now)
    {
        Pending = false;
        double hp = bot.Player.HealthController.GetBodyPartHealth(_limb, false).Current;
        int effects = Effects(bot, _limb);
        double remaining = _attempted.MedKitComponent?.HpResource ?? _attempted.StackObjectsCount;
        bool useful = hp > _hpBefore || (_effectsBefore & ~effects) != 0;
        bool interrupted = Interrupted;
        Interrupted = false;
        _retryAfter = useful || interrupted ? 0f : now + 12f;
        bot.DiagnosticJournal?.Detail(
            bot,
            "H01",
            "first-aid-result",
            new
            {
                part = _limb.ToString(),
                hpBefore = _hpBefore,
                hp,
                effectsBefore = _effectsBefore,
                effects,
                woundsBefore = Describe(_effectsBefore),
                woundsAfter = Describe(effects),
                cleared = Describe(_effectsBefore & ~effects),
                added = Describe(effects & ~_effectsBefore),
                depletedWithoutChange = remaining < _resourceBefore && hp == _hpBefore && effects == _effectsBefore,
                spent = _resourceBefore - remaining,
                useful,
                interrupted,
            }
        );
        if (useful || interrupted)
        {
            _attempted = null;
        }
        return useful;
    }

    internal bool Blocked(BotComponent bot, Meds med, EBodyPart part, float now)
    {
        if (Pending || now >= _retryAfter || part != _limb || !ReferenceEquals(med, _attempted))
        {
            return false;
        }
        int effects = Effects(bot, part);
        return (effects & 6) == 0
            && effects == _effectsBefore
            && bot.Player.HealthController.GetBodyPartHealth(part, false).Current == _hpBefore;
    }

    // Stays true during a use and through the pause the game puts between two uses. Ready is false in both.
    internal bool Needed(BotComponent bot, float now)
    {
        var first = bot.BotOwner.Medecine?.FirstAid;
        if (first == null)
        {
            return false;
        }
        if (first.Using)
        {
            return true;
        }
        if (!Scoped(bot))
        {
            first.FindDamagedPart();
            return first.Damaged && first.HaveSmth2Use;
        }
        var health = bot.Player.HealthController;
        try
        {
            var allowed = bot.BotOwner.Settings.FileSettings.Mind.MEDS_ONLY_SAFE_CONTAINER ? _secure : _carried;
            bot.Player.InventoryController.GetAcceptableItemsNonAlloc<Meds>(allowed, _items);
            foreach (var part in _parts)
            {
                foreach (var med in _items)
                {
                    if (med is not Stimulator && !Blocked(bot, med, part, now) && Useful(bot, med, part) && health.CanApplyItem(med, part))
                    {
                        return true;
                    }
                }
            }
            return false;
        }
        finally
        {
            _items.Clear();
        }
    }

    internal bool Ready(BotComponent bot, float now)
    {
        var first = bot.BotOwner.Medecine?.FirstAid;
        if (first == null)
        {
            return false;
        }
        bool native = first.ShallStartUse();
        if (!Scoped(bot))
        {
            return native;
        }
        if (!native)
        {
            return TryFracture(bot, true, now);
        }
        if (first._bodyPartToHeal is not EBodyPart part || first.CurUsingMeds is not Meds selected)
        {
            return native;
        }
        var controller = bot.Player.HealthController;
        if (controller.IsBodyPartDestroyed(part) || controller.GetBodyPartHealth(part, false).Current <= 0f)
        {
            return Alternative(bot, now);
        }
        if (!first.IsBleeding)
        {
            return !Blocked(bot, selected, part, now) && Useful(bot, selected, part) || TryFracture(bot, true, now);
        }
        var health = bot.Player.HealthController;
        var effect =
            health.FindActiveEffect<IHeavyBleeding>(part) != null ? EDamageEffectType.HeavyBleeding : EDamageEffectType.LightBleeding;
        if (effect == EDamageEffectType.LightBleeding && health.FindActiveEffect<ILightBleeding>(part) == null)
        {
            return !Blocked(bot, selected, part, now) && Useful(bot, selected, part);
        }
        var hp = health.GetBodyPartHealth(part, false);
        float deficit = health.IsBodyPartDestroyed(part) ? 0f : Math.Max(0f, hp.Maximum - hp.Current);

        int Rank(Meds med)
        {
            if (
                med is Stimulator
                || med.HealthEffectsComponent?.DamageEffects.TryGetValue(effect, out var spec) != true
                || !health.CanApplyItem(med, part)
            )
            {
                return 0;
            }
            var kit = med.MedKitComponent;
            if (kit == null)
            {
                return 2;
            }
            if (kit.HpResource < spec.Cost)
            {
                return 0;
            }
            return kit.HpResource - Math.Min(deficit, Math.Max(0f, kit.HpResourceRate)) >= spec.Cost ? 2 : 1;
        }

        int best = Rank(selected);
        if (best == 2)
        {
            return true;
        }
        try
        {
            var allowed = bot.BotOwner.Settings.FileSettings.Mind.MEDS_ONLY_SAFE_CONTAINER ? _secure : _carried;
            bot.Player.InventoryController.GetAcceptableItemsNonAlloc<Meds>(allowed, _items);
            foreach (var med in _items)
            {
                int rank = Rank(med);
                if (rank <= best)
                {
                    continue;
                }
                first.CurUsingMeds = med;
                best = rank;
                if (best == 2)
                {
                    break;
                }
            }
            return best > 0;
        }
        finally
        {
            _items.Clear();
        }
    }

    // A native bleeding priority can keep choosing the same destroyed part.
    // Preserve dedicated bleed control and select another live injury if possible.
    private bool Alternative(BotComponent bot, float now)
    {
        var first = bot.BotOwner.Medecine.FirstAid;
        var health = bot.Player.HealthController;
        try
        {
            var allowed = bot.BotOwner.Settings.FileSettings.Mind.MEDS_ONLY_SAFE_CONTAINER ? _secure : _carried;
            bot.Player.InventoryController.GetAcceptableItemsNonAlloc<Meds>(allowed, _items);
            int best = 0;
            foreach (var part in _parts)
            {
                bool heavy = health.FindActiveEffect<IHeavyBleeding>(part) != null;
                bool light = health.FindActiveEffect<ILightBleeding>(part) != null;
                foreach (var med in _items)
                {
                    if (med is Stimulator || Blocked(bot, med, part, now) || !Useful(bot, med, part) || !health.CanApplyItem(med, part))
                    {
                        continue;
                    }
                    bool handlesHeavy =
                        heavy && med.HealthEffectsComponent?.DamageEffects.ContainsKey(EDamageEffectType.HeavyBleeding) == true;
                    bool handlesLight =
                        light && med.HealthEffectsComponent?.DamageEffects.ContainsKey(EDamageEffectType.LightBleeding) == true;
                    int priority =
                        handlesHeavy ? 3
                        : handlesLight ? 2
                        : 1;
                    if (priority <= best)
                    {
                        continue;
                    }
                    first.CurUsingMeds = med;
                    first._bodyPartToHeal = part;
                    best = priority;
                    if (best == 3)
                    {
                        return true;
                    }
                }
            }
            return best > 0;
        }
        finally
        {
            _items.Clear();
        }
    }

    private static readonly EBodyPart[] _parts =
    {
        EBodyPart.Head,
        EBodyPart.Chest,
        EBodyPart.Stomach,
        EBodyPart.LeftArm,
        EBodyPart.RightArm,
        EBodyPart.LeftLeg,
        EBodyPart.RightLeg,
    };

    internal static bool BleedingOnLivePart(BotComponent bot)
    {
        var health = bot.Player.HealthController;
        foreach (var part in _parts)
        {
            if (!health.IsBodyPartDestroyed(part) && health.GetBodyPartHealth(part, false).Current > 0f && (Effects(bot, part) & 6) != 0)
            {
                return true;
            }
        }
        return false;
    }

    internal bool TryFracture(BotComponent bot, bool select, float now)
    {
        var first = bot.BotOwner.Medecine.FirstAid;
        if (
            first == null
            || bot.BotOwner.Medecine.Using
            || !first.CanUseByTime()
            || bot.BotOwner.WeaponManager.Grenades.ThrowindNow
            || bot.BotOwner.WeaponManager.Reload.Reloading
        )
        {
            return false;
        }
        var health = bot.Player.HealthController;
        if (health.FindActiveEffect<IFracture>() == null)
        {
            return false;
        }
        try
        {
            var allowed = bot.BotOwner.Settings.FileSettings.Mind.MEDS_ONLY_SAFE_CONTAINER ? _secure : _carried;
            bot.Player.InventoryController.GetAcceptableItemsNonAlloc<Meds>(allowed, _items);
            foreach (var injury in health.FindActiveEffects<IFracture>())
            {
                var part = injury.BodyPart;
                if (health.IsBodyPartDestroyed(part) || health.GetBodyPartHealth(part, false).Current <= 0f)
                {
                    continue;
                }
                var hp = health.GetBodyPartHealth(part, false);
                double missing = Math.Max(0, hp.Maximum - hp.Current);
                foreach (var med in _items)
                {
                    if (
                        med is Stimulator
                        || med.HealthEffectsComponent?.DamageEffects.TryGetValue(EDamageEffectType.Fracture, out var treatment) != true
                        || med.MedKitComponent is { } kit
                            && kit.HpResource - Math.Min(missing, Math.Max(0, kit.HpResourceRate)) < treatment.Cost
                        || !health.CanApplyItem(med, part)
                        || Blocked(bot, med, part, now)
                    )
                    {
                        continue;
                    }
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
        finally
        {
            _items.Clear();
        }
    }

    internal static bool Useful(BotComponent bot, Meds med, EBodyPart part)
    {
        var health = bot.Player.HealthController;

        bool Treats(EDamageEffectType type)
        {
            return med.HealthEffectsComponent?.DamageEffects.TryGetValue(type, out var spec) == true
                && (med.MedKitComponent == null || med.MedKitComponent.HpResource >= spec.Cost);
        }

        var hp = health.GetBodyPartHealth(part, false);
        if ((hp.Current <= 0f || health.IsBodyPartDestroyed(part)) && med.MedKitComponent?.HpResourceRate > 0f)
        {
            return false;
        }
        var fraction = hp.Normalized;
        return med.MedKitComponent?.HpResource > 0
                && med.MedKitComponent.HpResourceRate > 0
                && !health.IsBodyPartDestroyed(part)
                && fraction < 1f
                && (
                    fraction < bot.BotOwner.Settings.FileSettings.Mind.PART_PERCENT_TO_HEAL
                    || part is EBodyPart.Head or EBodyPart.Chest && fraction <= .25f
                )
            || Treats(EDamageEffectType.HeavyBleeding) && health.FindActiveEffect<IHeavyBleeding>(part) != null
            || Treats(EDamageEffectType.LightBleeding) && health.FindActiveEffect<ILightBleeding>(part) != null
            || Treats(EDamageEffectType.Fracture)
                && health.FindActiveEffect<IFracture>(part) != null
                && !health.IsBodyPartDestroyed(part)
                && (
                    med.MedKitComponent is not { } kit
                    || kit.HpResource - Math.Min(Math.Max(0, hp.Maximum - hp.Current), Math.Max(0, kit.HpResourceRate))
                        >= med.HealthEffectsComponent.DamageEffects[EDamageEffectType.Fracture].Cost
                );
    }
}
