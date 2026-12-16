using System;
using EFT;
using HarmonyLib;
using SAIN;
using UnityEngine;

namespace PortBaseline;

// Arrange a real first aid and reveal the second actor only once the kit is in hand.
// Visibility, interruption, the native callback and the return to normal hands are observed.
internal sealed class DevFirstAidContactTrial
{
    private int episode = -1, stage;
    private float next, changed, lastReport;
    private Vector3 reveal;
    private const EBodyPart Part = EBodyPart.LeftArm;

    internal void Tick(int index, bool close, GameWorld world, Player actor, Player other,
        Action<string,string,object> record)
    {
        if (episode != index)
        {
            episode = index;
            stage = 0;
            next = changed = lastReport = 0;
        }
        float now = Time.time;
        if (now < next || actor == null || other == null || !SAINEnableClass.GetSAIN(actor.ProfileId, out var bot)
            || !FactoryDoorTrial.HoldLotPair(world, actor, other, stage >= 3)) return;
        next = now + .025f;
        other.AIData.BotOwner.ShootData.BlockFor(.5f);
        actor.AIData.BotOwner.ShootData.BlockFor(.5f);
        var health = actor.ActiveHealthController;
        var medical = bot.BotOwner.Medecine;
        var aid = medical.FirstAid;
        float Hp() => health.GetBodyPartHealth(Part,false).Current;
        if (stage == 0)
        {
            if (health == null || !DevContactSite.Find(actor.Position, 6.5f, out var origin, out reveal)) return;
            actor.Teleport(origin + Vector3.up * .03f);
            if (!DevDecisionConsumerTrial.HideOpponent(other,actor,record)) return;
            bot.BotOwner.Memory.DeleteInfoAboutEnemy(other);
            bot.EnemyController.RemoveEnemy(other.ProfileId);
            stage = -1;
            changed = now;
        }
        // Wait until spawn hands are ready before injuring the subject.
        if (stage == -1)
        {
            if (close) bot.Steering.LookToPoint(reveal + Vector3.up);
            if (now - changed < 6f || bot.BotOwner.WeaponManager.Reload.Reloading || medical.Using ||
                actor.HandsController is not Player.FirearmController) return;
            bot.BotOwner.Memory.DeleteInfoAboutEnemy(other);
            bot.EnemyController.RemoveEnemy(other.ProfileId);
            health.ChangeHealth(Part, 18f-Hp(), new());
            aid.Refresh();
            aid.CheckParts();
            record("aid-ready",actor.ProfileId,new { item=aid.CurUsingMeds?.GetType().Name,canApply=aid.CurUsingMeds != null && actor.HealthController.CanApplyItem(aid.CurUsingMeds,Part), reloading=bot.BotOwner.WeaponManager.Reload.Reloading });
            changed = now;
            stage = 1;
            record("aid-input",actor.ProfileId,new { close, hp=Hp(), other=other.ProfileId });
        }
        if (stage == 1)
        {
            if (!medical.Using && actor.HandsController is Player.FirearmController)
            {
                bool started = bot.SelfActions.DoFirstAid();
                if (started || now == changed) record("aid-request", actor.ProfileId, new { started, aid=aid.Using, medical=medical.Using, part=aid._bodyPartToHeal?.ToString(), kit=aid.CurUsingMeds?.GetType().Name });
            }
            if (aid.Using && actor.HandsController is IMedsController)
            {
                changed = now;
                stage = 2;
                record("aid-start",actor.ProfileId,new { close, hp=Hp() });
            }
        }
        if (stage <= 2 && close) bot.Steering.LookToPoint(reveal+Vector3.up);
        if (stage == 2 && now-changed>=.4f)
        {
            if (close)
            {
                other.Teleport(reveal+Vector3.up*.03f);
                bot.EnemyController.CheckAddEnemy(other);
            }
            stage = 3;
            record("aid-scene",actor.ProfileId,new { close, hp=Hp(), distance=Vector3.Distance(actor.Position,other.Position) });
        }
        if (stage == 3 && close) bot.Steering.LookToPoint(other.Position+Vector3.up);
        var enemy = bot.EnemyController.Enemies.TryGetValue(other.ProfileId, out var contact) ? contact : null;
        var decider = bot.Decision.SelfActionDecisions;
        var receipt = AccessTools.Property(decider.GetType(),"AidReceipt").GetValue(decider);
        bool interrupted = (bool)AccessTools.Property(receipt.GetType(),"Interrupted").GetValue(receipt);
        bool pending = (bool)AccessTools.Property(receipt.GetType(),"Pending").GetValue(receipt);
        bool restored = actor.HandsController is Player.FirearmController && !medical.Using && !pending;
        if (stage == 3 && restored)
        {
            stage = 4;
            record("aid-restored",actor.ProfileId,new { close, hp=Hp(), elapsed=now-changed });
        }
        if (now-lastReport < (stage == 3 ? .02f : stage == 2 ? .05f : .45f)) return;
        lastReport = now;
        record("aid-sample",actor.ProfileId,new { stage,close,hp=Hp(),aid=aid.Using,medical=medical.Using,
            hands=actor.HandsController?.GetType().Name,pending,interrupted,visible=enemy?.IsVisible,
            canShoot=enemy?.CanShoot,distance=enemy?.RealDistance,known=bot.EnemyController.KnownEnemies.Count,
            enabled=SAINPlugin.LoadedPreset.GlobalSettings.General.UseTacticalFirstAid,bot.TacticalOwner });
    }
}
