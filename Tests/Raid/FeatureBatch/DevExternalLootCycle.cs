using System;
using System.Linq;
using System.Reflection;
using BepInEx.Bootstrap;
using EFT;
using EFT.Interactive;
using HarmonyLib;
using SAIN;
using SAIN.Components;
using UnityEngine;
using UnityEngine.AI;

namespace PortBaseline;

// The DEV fixture moves the opponents and requests an ordinary loot scan. BigBrain,
// Looting Bots, Questing Bots and SAIN still choose every layer and action themselves.
internal sealed class DevExternalLootCycle
{
    private int episode = -1, phase;
    private float next, nextScan, engaged;
    private MethodInfo scan, asleep;
    private Component brain;
    private string firstLoot;
    internal int CapturePhase => phase;

    internal void Tick(int index, GameWorld world, Player actor, Player hostile, Action<string,string,object> record)
    {
        if (actor == null || hostile == null || Time.time < next || !SAINEnableClass.GetSAIN(actor.ProfileId, out var bot)) return;
        next = Time.time + .25f;
        if (index != episode)
        {
            if (Chainloader.PluginInfos.ContainsKey("com.chazut.orbit")
                || !Chainloader.PluginInfos.TryGetValue("me.skwizzy.lootingbots", out var lb)
                || !Chainloader.PluginInfos.TryGetValue("com.danw.questingbots", out var qb))
                throw new InvalidOperationException("The DEV loot cycle requires Looting Bots and Questing Bots without ORBIT");
            var lbAssembly = lb.Instance.GetType().Assembly;
            scan = AccessTools.DeclaredMethod(lbAssembly.GetType("LootingBots.External", true), "ForceBotToScanLoot");
            asleep = AccessTools.DeclaredMethod(qb.Instance.GetType().Assembly.GetType("QuestingBots.Controllers.BotRegistrationManager", true), "IsBotSleeping");
            brain = actor.GetComponent(lbAssembly.GetType("LootingBots.Components.LootingBrain", true));
            if (scan == null || asleep == null || brain == null) return;
            episode = index;
            phase = 0;
            firstLoot = null;
            nextScan = 0;
            record("external-loot-providers",actor.ProfileId,new { lb = lb.Metadata.Version.ToString(), qb = qb.Metadata.Version.ToString(), orbit = false });
        }
        actor.AIData.BotOwner.ShootData.BlockFor(.5f);
        hostile.AIData.BotOwner.ShootData.BlockFor(.5f);
        string layer = bot.BotOwner.Brain.ActiveLayerName();
        string loot = (string)AccessTools.Field(brain.GetType(),"ActiveLootId").GetValue(brain);
        bool hasLoot = (bool)AccessTools.Property(brain.GetType(),"IsBotLooting").GetValue(brain);
        var target = bot.GoalEnemy?.EnemyProfileId;
        record("external-loot-sample",actor.ProfileId,new {phase, layer, owner=bot.TacticalOwner, generation=bot.TacticalGeneration,
            loot, hasLoot, sleeping=asleep.Invoke(null,new object[]{actor.ProfileId}), visible=bot.GoalEnemy?.IsVisible, target});
        if (phase == 0)
        {
            var containers = UnityEngine.Object.FindObjectsOfType<LootableContainer>()
                .Where(c=>c.isActiveAndEnabled && c.ItemOwner?.RootItem!=null && c.DoorState!=EDoorState.Locked)
                .OrderBy(c=>(actor.Position-c.transform.position).sqrMagnitude);
            foreach (var container in containers)
            {
                if (!NavMesh.SamplePosition(container.transform.position, out var floor, 3f, NavMesh.AllAreas)) continue;
                actor.Teleport(floor.position+Vector3.up*.03f);
                if (!Withdraw(actor,hostile,bot,record)) continue;
                record("external-loot-site",actor.ProfileId,new {container=container.Id,hostile=hostile.ProfileId});
                phase=1;
                break;
            }
        }
        if (phase==1 || phase==3)
        {
            if (layer=="Looting" && bot.TacticalOwner=="looting" && hasLoot && !string.IsNullOrEmpty(loot))
            {
                if (phase==3)
                {
                    record("external-loot-resumed",actor.ProfileId,new {firstLoot,loot,generation=bot.TacticalGeneration,hostile=hostile.ProfileId});
                    phase=4;
                    return;
                }
                firstLoot=loot;
                if (!DevPerceptionAndDecisionTrial.Place(hostile,actor,false,7f,record)) return;
                bot.BotOwner.BotsGroup.AddEnemy(hostile, EBotEnemyCause.initial);
                bot.EnemyController.CheckAddEnemy(hostile);
                bot.Steering.LookToPoint(hostile.Position+Vector3.up);
                record("external-loot-exposed",actor.ProfileId,new {firstLoot,hostile=hostile.ProfileId});
                phase=2;
                engaged=0;
            }
            else if (Time.time>=nextScan)
            {
                nextScan=Time.time+4;
                scan.Invoke(null,new object[]{bot.BotOwner});
            }
        }
        if (phase==2 && bot.GoalEnemy?.EnemyProfileId==hostile.ProfileId && bot.GoalEnemy.IsVisible && bot.TacticalOwner=="combat")
        {
            if (engaged==0) engaged=Time.time;
            if (Time.time-engaged>=1 && Withdraw(actor,hostile,bot,record))
            {
                record("external-loot-withdrawn",actor.ProfileId,new {hostile=hostile.ProfileId});
                phase=3;
                nextScan=0;
            }
        }
    }

    private static bool Withdraw(Player actor, Player hostile, BotComponent bot, Action<string,string,object> record)
    {
        if (!DevDecisionConsumerTrial.HideOpponent(hostile,actor,record)) return false;
        bot.BotOwner.BotsGroup.RemoveEnemy(hostile);
        bot.BotOwner.Memory.DeleteInfoAboutEnemy(hostile);
        bot.EnemyController.RemoveEnemy(hostile.ProfileId);
        return true;
    }
}
