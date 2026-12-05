using System;
using System.Linq;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using HarmonyLib;
using SAIN;
using SAIN.Components;
using UnityEngine;

namespace PortBaseline;

// Use a real effect, the actor's carried kit and the native operation callbacks.
// The probe never simulates the health result or removes a bleed itself.
internal sealed class DevFirstAidTrial
{
    private const EBodyPart Part = EBodyPart.LeftArm;
    private int episode=-1,stage;
    private float next,usedAt,startingResource;
    private Meds kit,used;

    internal void Tick(int index,GameWorld world,Player actor,Player hostile,Action<string,string,object> record)
    {
        if (episode!=index) { episode=index; stage=0; next=0; kit=used=null; }
        if (stage>=4 || Time.time<next || actor==null || hostile==null ||
            !SAINEnableClass.GetSAIN(actor.ProfileId,out var bot) ||
            !FactoryDoorTrial.HoldOnlyLotOpponent(world,actor,hostile)) return;
        next=Time.time+.12f;
        hostile.AIData.BotOwner.ShootData.BlockFor(.5f);
        var health=actor.ActiveHealthController;
        var first=bot.BotOwner.Medecine.FirstAid;
        if (health==null || first==null) return;
        var policy=typeof(BotComponent).Assembly.GetType("SAIN.SAINComponent.Classes.TacticalFirstAid",true);
        bool Useful(Meds item) => (bool)AccessTools.Method(policy,"Useful").Invoke(null,new object[]{bot,item,Part});
        bool Bleeding() => health.FindActiveEffect<IHeavyBleeding>(Part)!=null;
        if (stage==0)
        {
            kit=actor.Inventory.GetPlayerItems(EPlayerItems.Equipment).OfType<Meds>()
                .FirstOrDefault(m=>m.TemplateId.ToString()=="590c678286f77426c9660122");
            if (kit==null || !DevDecisionConsumerTrial.HideOpponent(hostile,actor,record) ||
                health.IsBodyPartDestroyed(Part) || health.GetBodyPartHealth(Part,false).Normalized<.999f || Bleeding()) return;
            bot.EnemyController.RemoveEnemy(hostile.ProfileId);
            bool healthy=Useful(kit);
            var bleed=AccessTools.Inner(typeof(ActiveHealthController),"HeavyBleeding");
            var add=typeof(ActiveHealthController).GetMethods(AccessTools.all)
                .Single(m=>m.Name=="AddEffect" && m.IsGenericMethodDefinition && m.GetParameters().Length==6);
            add.MakeGenericMethod(bleed).Invoke(health,new object[]{Part,0f,120f,0f,null,null});
            stage=1;
            record("lot3-aid-input",actor.ProfileId,new {part=Part.ToString(),healthy,item=kit.Id.ToString()});
        }
        if (stage==1 && Bleeding())
        {
            var component=kit.MedKitComponent;
            float cost=kit.HealthEffectsComponent.DamageEffects[EDamageEffectType.HeavyBleeding].Cost;
            if (cost<=0f || component.HpResource<cost) return;
            float saved=component.HpResource;
            bool insufficient,exact;
            try
            {
                component.HpResource=cost-1f;
                insufficient=Useful(kit);
                component.HpResource=cost;
                exact=Useful(kit);
            }
            finally { component.HpResource=saved; }
            first.Refresh();
            stage=2;
            record("lot3-aid-cost",actor.ProfileId,new {item=kit.Id.ToString(),part=Part.ToString(),cost,insufficient,exact,
                hp=health.GetBodyPartHealth(Part,false).Normalized});
        }
        if (stage==2)
        {
            if (!first.Using)
            {
                var test=Activator.CreateInstance(policy,true);
                if ((bool)AccessTools.Method(policy,"Ready").Invoke(test,new object[]{bot}) && first._bodyPartToHeal==Part)
                    first.ApplyToSelf();
            }
            if (!first.Using || first._bodyPartToHeal!=Part || first.CurUsingMeds is not Meds med) return;
            used=med;
            startingResource=med.MedKitComponent?.HpResource ?? -1f;
            usedAt=Time.time;
            stage=3;
            record("lot3-aid-active",actor.ProfileId,new {item=used.Id.ToString(),part=Part.ToString(),resource=startingResource});
        }
        else if (stage==3 && !first.Using && !Bleeding() && actor.HandsController is Player.FirearmController)
        {
            stage=4;
            record("lot3-aid-finished",actor.ProfileId,new {item=used.Id.ToString(),part=Part.ToString(),
                resource=used.MedKitComponent?.HpResource ?? -1f,remainingUseful=Useful(used),elapsed=Time.time-usedAt});
        }
    }
}
