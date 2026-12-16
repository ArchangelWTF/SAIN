using System;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
using SAIN;
using SAIN.Components;
using SAIN.Preset.Shared.Enums;
using UnityEngine;

namespace PortBaseline;

// Inputs alter the controlled PMC's inventory or the paired enemy's position.
// The regular component updates choose the slot and own cancellation.
internal sealed class DevLoadoutTrial
{
    private int episode = -1;
    private int stage;
    private float nextSample, entered;
    private Weapon primary, sidearm;
    internal bool SawReadySidearm(int index) => episode == index && stage >= 3;

    internal void Tick(int index, string variant, GameWorld world, Player actor, Player enemy,
        Action<string,string,object> record)
    {
        if (episode != index)
        {
            episode = index;
            stage = 0;
            nextSample = 0;
            primary = sidearm = null;
        }
        if (stage >= 5 || Time.time < nextSample || actor == null || enemy == null ||
            !SAINEnableClass.GetSAIN(actor.ProfileId, out var bot) ||
            !FactoryDoorTrial.HoldLotPair(world, actor, enemy,variant!="sidearm-recovery" || stage>=2)) return;
        nextSample = Time.time + .16f;
        enemy.AIData.BotOwner.ShootData.BlockFor(.5f);
        if (variant == "surgical-contact") Surgery(bot, enemy, record);
        else Sidearm(bot, enemy, record);
    }

    private void Sidearm(BotComponent bot, Player enemy, Action<string,string,object> record)
    {
        var actor = bot.Player;
        var selector = bot.BotOwner.WeaponManager.Selector;
        var held = (actor.HandsController as Player.FirearmController)?.Item;
        if (stage == 0)
        {
            var gear = actor.Inventory.Equipment;
            primary = gear.GetSlot(EquipmentSlot.FirstPrimaryWeapon)?.ContainedItem as Weapon;
            sidearm = gear.GetSlot(EquipmentSlot.Holster)?.ContainedItem as Weapon;
            if (primary == null || sidearm?.GetCurrentMagazine()?.Count is not > 1 || held != primary ||
                !(DevContactSite.Arrange(actor,enemy,record) || DevPerceptionAndDecisionTrial.Place(enemy, actor, false, 5f, record))) return;
            stage = 1;
        }
        if (stage == 1)
        {
            bot.Steering.LookToPoint(enemy.Position + Vector3.up);
            if (bot.GoalEnemy?.EnemyProfileId != enemy.ProfileId || !bot.GoalEnemy.IsVisible || held != primary ||
                bot.GoalEnemy.RealDistance > 30f || !selector.IsWeaponReady || bot.BotOwner.WeaponManager.Reload.Reloading ||
                primary.GetCurrentMagazine() is not { } magazine) return;
            while (magazine.Count > 0)
            {
                int previous = magazine.Count;
                if (!magazine.Cartridges.PopToNowhere(actor.InventoryController).Succeeded || magazine.Count >= previous) return;
            }
            stage = 2;
            record("lot3-loadout-input", bot.ProfileId, new { target = enemy.ProfileId, primary = primary.Id.ToString(),
                sidearm = sidearm.Id.ToString(), remaining = magazine.Count, distance = bot.GoalEnemy.RealDistance });
        }
        else if (stage == 2 && held == sidearm && selector.IsWeaponReady &&
                 DevDecisionConsumerTrial.HideOpponent(enemy, actor, record))
        {
            // A hidden contact becomes stale naturally. Deleting its memory here
            // makes SAIN yield combat and another layer immediately draw a rifle.
            entered = Time.time;
            stage = 3;
            record("lot3-sidearm-held", bot.ProfileId, new { target = enemy.ProfileId, item = held.Id.ToString() });
        }
        else if (stage == 3 && held == primary && selector.IsWeaponReady)
        {
            stage = 5;
            record("lot3-primary-held", bot.ProfileId, new { target = enemy.ProfileId, item = held.Id.ToString(),
                elapsed = Time.time - entered });
        }
    }

    private void Surgery(BotComponent bot, Player enemy, Action<string,string,object> record)
    {
        var actor = bot.Player;
        var kit = bot.BotOwner.Medecine.SurgicalKit;
        var health = actor.ActiveHealthController;
        if (kit == null || health == null) return;
        if (stage == 0)
        {
            if (!DevDecisionConsumerTrial.HideOpponent(enemy, actor, record)) return;
            bot.EnemyController.RemoveEnemy(enemy.ProfileId);
            health.DestroyBodyPart(EBodyPart.LeftArm, EDamageType.Fall);
            if (!health.IsBodyPartDestroyed(EBodyPart.LeftArm)) return;
            stage = 1;
            record("lot3-surgery-input", bot.ProfileId, new { target = enemy.ProfileId, part = "LeftArm" });
        }
        if (stage == 1)
        {
            if (!kit.Using && kit.ShallStartUse()) kit.ApplyToCurrentPart();
            if (!kit.Using || kit._bodyPartToHeal != EBodyPart.LeftArm) return;
            entered = Time.time;
            stage = 2;
            record("lot3-surgery-active", bot.ProfileId, new { target = enemy.ProfileId, part = "LeftArm" });
            CheckLean(bot, enemy, true, record);
        }
        else if (stage == 2 && Time.time - entered >= 1.5f && kit.Using &&
                 DevPerceptionAndDecisionTrial.Place(enemy, actor, false, 6f, record))
        {
            bot.EnemyController.CheckAddEnemy(enemy);
            bot.Steering.LookToPoint(enemy.Position + Vector3.up);
            entered = Time.time;
            stage = 3;
            record("lot3-surgery-threat", bot.ProfileId, new { target = enemy.ProfileId, distance = Vector3.Distance(actor.Position, enemy.Position) });
        }
        else if (stage == 3 && !kit.Using && kit._lastIsCanceled && health.IsBodyPartDestroyed(EBodyPart.LeftArm))
        {
            stage = 4;
            record("lot3-surgery-canceled", bot.ProfileId, new { target = enemy.ProfileId, elapsed = Time.time - entered });
        }
        else if (stage == 4 && actor.HandsController is Player.FirearmController gun &&
                 bot.BotOwner.WeaponManager.Selector.IsWeaponReady)
        {
            stage = 5;
            record("lot3-surgery-hands-ready", bot.ProfileId, new { target = enemy.ProfileId,
                item = gun.Item.Id.ToString(), elapsed = Time.time - entered });
            CheckLean(bot, enemy, false, record);
        }
    }

    private static void CheckLean(BotComponent bot, Player enemy, bool treatment, Action<string,string,object> record)
    {
        var lean=bot.Mover.Lean;
        var before=lean.LeanDirection;
        bool guarded=(bool)AccessTools.Property(bot.Medical.GetType(),"ProtectPosture").GetValue(bot.Medical);
        try
        {
            lean.FastLean(LeanSetting.Left);
            record("lot3-treatment-posture",bot.ProfileId,new {target=enemy.ProfileId,treatment,guarded,
                lean=lean.LeanDirection.ToString(), refusedJump=treatment && guarded && !bot.Mover.TryJump()});
        }
        finally { lean.FastLean(before); }
    }
}
