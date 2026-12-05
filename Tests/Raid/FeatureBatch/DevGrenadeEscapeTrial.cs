using System;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using SAIN;
using SAIN.Components;
using SAIN.Interop;
using SAIN.SAINComponent.SubComponents;
using UnityEngine;
using UnityEngine.AI;

namespace PortBaseline;

// The controlled input for G06 is one registered EFT object noticed by both bots.
// Their reactions, paths, destination reservations and actual movement remain native.
internal sealed class DevGrenadeEscapeTrial
{
    private bool arranged, requested;
    private int episode = -1;
    private float next, nextThrow;
    private Vector3 startLead, startMate;
    internal bool RecordingReady { get; private set; }

    internal void Tick(int index,GameWorld world,DevActors actors,Action<Player> protect,Action<string,string,object> record)
    {
        if (episode != index)
        {
            episode=index;
            requested=arranged=RecordingReady=false;
            next=nextThrow=0;
        }
        float now=Time.time;
        if (now<next || actors.Usec is not { } lead || actors.Bear is not { } enemy) return;
        next=now+.10f;
        protect(lead); protect(enemy);
        if (!actors.PollDoorActor(world,true,out _) || actors.DoorAlly is not { } mate ||
            !SAINEnableClass.GetSAIN(lead.ProfileId,out var a) || !SAINEnableClass.GetSAIN(mate.ProfileId,out var b) ||
            !a.Squad.Members.ContainsKey(mate.ProfileId)) return;
        protect(mate);
        lead.AIData.BotOwner.ShootData.BlockFor(.4f);
        enemy.AIData.BotOwner.ShootData.BlockFor(.4f);
        mate.AIData.BotOwner.ShootData.BlockFor(.4f);
        if (!arranged)
        {
            if (!DevContactSite.Arrange(lead,enemy,record,12f)) return;
            var side=Vector3.Cross(Vector3.up,(enemy.Position-lead.Position).normalized);
            if (!NavMesh.SamplePosition(lead.Position+side,out var hit,.8f,NavMesh.AllAreas)) return;
            mate.Teleport(hit.position+Vector3.up*.03f);
            startLead=lead.Position;
            startMate=mate.Position;
            a.Info.SetPersonality(SAIN.Preset.Shared.Models.Preset.Personalities.EPersonality.Chad);
            b.Info.SetPersonality(SAIN.Preset.Shared.Models.Preset.Personalities.EPersonality.Rat);
            arranged=true;
            RecordingReady=true;
            nextThrow=now+3;
        }
        if (!requested && now>=nextThrow)
        {
            lead.Teleport(startLead); mate.Teleport(startMate);
            var forward=Vector3.ProjectOnPlane(enemy.Position-startLead,Vector3.up).normalized;
            if (!NavMesh.SamplePosition((startLead+startMate)*.5f+forward*4f,out var floor,1f,NavMesh.AllAreas)) return;
            var item=Singleton<ItemFactory>.Instance.CreateItem(MongoID.Generate(true),"58d3db5386f77426186285a0",null) as ThrowWeap;
            var view=Singleton<ObjectsFactory>.Instance.CreateItem(item,true);
            try
            {
                var settings=UnityEngine.Object.Instantiate(view.GetComponent<GrenadePrefab>().GrenadeItself);
                var p=floor.position+Vector3.up*.15f;
                var stimulus=world.GrenadeFactory.Create(settings,p,Quaternion.identity,Vector3.zero,item,enemy.ProfileId);
                world.RegisterGrenade(stimulus);
                foreach (var member in new[]{a,b})
                {
                    var reaction=member.Grenade.GrenadeReactionClass;
                    if (!reaction.EnemyGrenadesList.ContainsKey(stimulus))
                        reaction.EnemyGrenadeThrown(stimulus,p,enemy.ProfileId);
                    reaction.EnemyGrenadesList[stimulus]=new GrenadeTrackerClass(member,stimulus,p,.2f,true);
                }
                requested=true;
                record("lot4-hostile-throw-input",enemy.ProfileId,new { first=lead.ProfileId,second=mate.ProfileId,
                    item=item.Id.ToString(), origin="registered-stimulus", projectile=stimulus.GetInstanceID() });
            }
            finally { UnityEngine.Object.Destroy(view); }
        }
        Sample(a); Sample(b);
        void Sample(BotComponent bot)
        {
            var reaction=bot.Grenade.GrenadeReactionClass;
            var danger=reaction.DangerGrenade;
            if (danger?.Grenade==null) return;
            RecordingReady=true;
            var route=bot.Mover.ActivePath;
            var goal=route?.Destination ?? Vector3.zero;
            var point=danger.DangerPoint;
            var pos=bot.Position;
            record("lot4-native-escape",bot.ProfileId,new {group=lead.ProfileId,enemy=enemy.ProfileId,
                item=danger.Grenade.WeaponSource?.Id.ToString(),owner=danger.Grenade.ProfileId,grenade=danger.Grenade.GetInstanceID(),
                danger=new[]{point.x,point.y,point.z},pos=new[]{pos.x,pos.y,pos.z},goal=new[]{goal.x,goal.y,goal.z},
                moving=route?.Moving==true,velocity=bot.Player.Velocity.magnitude,
                age=danger.TimeSinceThrown,noticed=danger.CanReact,mode=reaction.Reaction.ToString(),
                action=bot.BotActivation.CurrentAction?.GetType().Name,caption=SAINExternal.GetActiveTacticalAction(bot.ProfileId),
                target=bot.GoalEnemy?.EnemyProfileId,personalAge=bot.GoalEnemy?.TimeSinceSeen,
                personality=bot.Info.Personality.ToString()});
        }
    }
}
