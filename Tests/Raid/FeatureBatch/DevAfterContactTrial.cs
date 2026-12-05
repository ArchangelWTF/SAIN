using System;
using EFT;
using HarmonyLib;
using SAIN;
using UnityEngine;

namespace PortBaseline;

// The only inputs are moving the hostile and clearing its contact on withdrawal.
// The live brain owns the recovery action, ready stance and return to combat.
internal sealed class DevAfterContactTrial
{
    private int episode = -1, stage;
    private float next, since;
    private bool watched;

    internal void Tick(int index, bool interrupt, GameWorld world, Player actor, Player hostile,
        Action<string,string,object> record)
    {
        if (episode != index)
        {
            episode = index;
            stage = 0;
            next = 0;
            watched = false;
        }
        if (stage == 4 || Time.time < next || actor == null || hostile == null ||
            !SAINEnableClass.GetSAIN(actor.ProfileId,out var bot) ||
            !FactoryDoorTrial.HoldOnlyLotOpponent(world,actor,hostile)) return;
        next = Time.time + .2f;
        hostile.AIData.BotOwner.ShootData.BlockFor(.5f);
        actor.AIData.BotOwner.ShootData.BlockFor(.5f);
        if (stage == 0)
        {
            if (!DevContactSite.Arrange(actor,hostile,record) &&
                !DevPerceptionAndDecisionTrial.Place(hostile,actor,false,5f,record)) return;
            bot.EnemyController.CheckAddEnemy(hostile);
            stage = 1;
            since = Time.time;
        }
        if (stage == 1)
        {
            bot.Steering.LookToPoint(hostile.Position+Vector3.up);
            if (bot.GoalEnemy?.EnemyProfileId != hostile.ProfileId || !bot.GoalEnemy.IsVisible ||
                bot.ActiveLayer.ToString() != "Combat" || Time.time-since < 2.5f) return;
            record("lot3-confirmed-contact",actor.ProfileId,new { target=hostile.ProfileId, interrupt });
            if (!DevDecisionConsumerTrial.HideOpponent(hostile,actor,record)) return;
            bot.BotOwner.BotsGroup.RemoveEnemy(hostile);
            bot.BotOwner.Memory.DeleteInfoAboutEnemy(hostile);
            bot.EnemyController.RemoveEnemy(hostile.ProfileId);
            stage = 2;
        }
        var mover = bot.Mover;
        var cfg = SAINPlugin.LoadedPreset.GlobalSettings.General;
        float elapsed = Time.time - (float)AccessTools.Field(mover.GetType(),"_lastCombatTime").GetValue(mover);
        var recovery = bot.CurrentAction?.GetType().Name;
        bool visible = bot.GoalEnemy?.IsVisible == true;
        bool sampled = recovery == "AfterContactAction";
        watched |= sampled;
        bool ready = !actor.MovementContext._isInPatrol;
        if (stage == 2 && elapsed > 0 && !visible)
        {
            bool wantedPatrol = (bool)AccessTools.Method(mover.GetType(),"WantsPatrolStance").Invoke(mover,null);
            record("lot3-postcombat-stance",actor.ProfileId,new {target=hostile.ProfileId,elapsed,ready,wantedPatrol,
                window=cfg.PostCombatReadySeconds,enabled=cfg.HoldPostCombatReady,watched,recovery});
            if (interrupt && sampled && elapsed > 4f && DevPerceptionAndDecisionTrial.Place(hostile,actor,false,7f,record))
            {
                bot.EnemyController.CheckAddEnemy(hostile);
                bot.Steering.LookToPoint(hostile.Position+Vector3.up);
                stage = 3;
            }
            else if (!interrupt && elapsed>cfg.PostCombatReadySeconds && wantedPatrol && !ready) stage=4;
        }
        else if (stage == 3)
        {
            bot.Steering.LookToPoint(hostile.Position+Vector3.up);
            if (visible && bot.GoalEnemy.EnemyProfileId==hostile.ProfileId && bot.ActiveLayer.ToString()=="Combat" && !sampled)
            {
                record("lot3-postcombat-reacquired",actor.ProfileId,new {target=hostile.ProfileId,watched,ready,recovery});
                stage=4;
            }
        }
    }
}
