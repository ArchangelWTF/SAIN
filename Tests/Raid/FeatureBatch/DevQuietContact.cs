using System;
using SAIN.Components;
using SAIN.Preset.Shared.Enums;
using EFT;
using HarmonyLib;
using SAIN.Components.PlayerComponentSpace;
using SAIN.Classes.Bot.Sense.Hearing;
using SAIN.Classes;
using SAIN;
using UnityEngine;
using UnityEngine.AI;

namespace PortBaseline;

// Require a continuous stationary interval at <3m and a positive sound control.
// Natural sightings or movement invalidate the interval.
internal sealed class DevQuietContact
{
    private int episode=-1;
    private int stage;
    private float next, since;
    private Vector3 origin, observer;
    private bool heardBefore;
    private float nextPlacement;
    private readonly Harmony gaze = new("local.dev.portbaseline.stationary-observer");
    private static BotComponent observerBot;
    private static BotComponent silentTarget;
    private static Vector3 awayDirection;
    private static string targetId;
    private static ShootData observerFire,targetFire;
    private static float lastSourceSound;
    private static bool isolateEmitter;
    private static int mutedEvents;
    private static Action<string,string,object> write;

    private static bool ObserveSource(PlayerComponent __instance,SAINSoundType InSoundType)
    {
        if (__instance.ProfileId!=targetId) return true;
        if (isolateEmitter) { mutedEvents++; return false; }
        lastSourceSound=Time.time;
        write?.Invoke("lot3-stationary-source",targetId,new { sound=InSoundType.ToString() });
        return true;
    }

    private static bool AllowPhysicalGait(PlayerSoundController __instance)
    {
        if (!isolateEmitter || silentTarget==null || !ReferenceEquals(__instance,silentTarget.PlayerComponent.SoundController)) return true;
        mutedEvents++;
        return false;
    }

    private static void ObserveHearingInput(HearingInput __instance, SoundEvent Sound)
    {
        if (observerBot==null || !ReferenceEquals(observerBot.Hearing.HearingInput,__instance) ||
            Sound.PlayerComponent?.ProfileId!=targetId) return;
        lastSourceSound=Time.time;
        write?.Invoke("lot3-stationary-input",targetId,new { sound=Sound.SoundType.ToString() });
    }

    private static bool KeepPairQuiet(ShootData __instance,ref bool __result)
    {
        if (!ReferenceEquals(observerFire,__instance) && !ReferenceEquals(targetFire,__instance)) return true;
        __result=false;
        return false;
    }

    private static void MaintainGaze(BotComponent bot, ref Vector3 targetDirection)
    {
        if (ReferenceEquals(observerBot, bot)) targetDirection = awayDirection;
        else if (ReferenceEquals(silentTarget, bot)) targetDirection = -awayDirection;
    }

    internal void Release()
    {
        if (observerBot == null) return;
        gaze.UnpatchSelf();
        observerBot = null;
        silentTarget=null;
        isolateEmitter=false;
        targetId=null;
        observerFire=targetFire=null;
        write=null;
    }

    internal void Tick(int index,GameWorld world,Player actor,Player target,Action<string,string,object> record,bool isolate=false)
    {
        if (episode!=index) { episode=index; stage=0; next=nextPlacement=0; }
        if (stage>=3 || actor==null || target==null || Time.time<next ||
            !SAINEnableClass.GetSAIN(actor.ProfileId,out var bot) || !FactoryDoorTrial.HoldLotPair(world,actor,target,false)) return;
        next=Time.time+.08f;
        actor.AIData.BotOwner.ShootData.BlockFor(.5f);
        target.AIData.BotOwner.ShootData.BlockFor(.5f);
        if (stage==0)
        {
            if (Time.time<nextPlacement) return;
            nextPlacement=Time.time+1f;
            if (!PlaceBehind(actor,target))
            {
                if (!DevContactSite.Arrange(actor,target,record)) return;
                var axis=Vector3.ProjectOnPlane(target.Position-actor.Position,Vector3.up).normalized;
                if (!NavMesh.SamplePosition(actor.Position+axis*2.2f,out var floor,.45f,NavMesh.AllAreas)) return;
                target.Teleport(floor.position+Vector3.up*.03f);
            }
            awayDirection = Vector3.ProjectOnPlane(actor.Position-target.Position, Vector3.up).normalized;
            if (observerBot == null)
            {
                gaze.Patch(AccessTools.Method(bot.PlayerComponent.CharacterController.GetType(),"SetTargetLookDirection"),
                    prefix:new HarmonyMethod(typeof(DevQuietContact), nameof(MaintainGaze)));
                observerBot = bot;
                SAINEnableClass.GetSAIN(target.ProfileId,out silentTarget);
                observerFire=actor.AIData.BotOwner.ShootData;
                targetFire=target.AIData.BotOwner.ShootData;
                targetId=target.ProfileId;
                isolateEmitter=isolate;
                mutedEvents=0;
                write=record;
                lastSourceSound=Time.time;
                gaze.Patch(AccessTools.Method(typeof(ShootData),nameof(ShootData.Shoot)),
                    prefix:new HarmonyMethod(typeof(DevQuietContact),nameof(KeepPairQuiet)));
                gaze.Patch(AccessTools.Method(typeof(PlayerComponent),"AddCachedAISoundEvent"),
                    prefix:new HarmonyMethod(typeof(DevQuietContact),nameof(ObserveSource)));
                gaze.Patch(AccessTools.Method(typeof(HearingInput),nameof(HearingInput.CheckAddSoundToCache)),
                    prefix:new HarmonyMethod(typeof(DevQuietContact),nameof(ObserveHearingInput)));
                if (isolate) gaze.Patch(AccessTools.Method(typeof(PlayerSoundController),"CaptureAiMovement"),
                    prefix:new HarmonyMethod(typeof(DevQuietContact),nameof(AllowPhysicalGait)));
                observerFire.EndShoot();
                targetFire.EndShoot();
            }
            FaceAway(actor,target);
            origin=target.Position;
            observer=actor.Position;
            since=Time.time+3f;
            stage=-1;
        }
        if (stage==-1)
        {
            if (Time.time<since || Time.time-lastSourceSound<1.5f) return;
            if (Vector3.Dot(actor.LookDirection, awayDirection)<.6f) return;
            bot.EnemyController.RemoveEnemy(target.ProfileId);
            since=Time.time;
            heardBefore=false;
            stage=1;
        }
        var enemy=bot.EnemyController.GetEnemy(target.ProfileId,false);
        var heard=enemy?.KnownPlaces.LastHeardPlace;
        var toward=target.Position-actor.Position;
        if(stage==1) FaceAway(actor,target);
        bot.Steering.LookToPoint(actor.Position+Vector3.up-toward.normalized*8f);
        if (stage==1)
        {
            if (lastSourceSound>=since)
            {
                since=lastSourceSound+1.5f;
                return;
            }
            if (toward.magnitude>3f || (target.Position-origin).sqrMagnitude>.04f ||
                (actor.Position-observer).sqrMagnitude>.04f || Vector3.Dot(actor.LookDirection,toward.normalized)>-.3f ||
                enemy?.IsVisible==true || Physics.Linecast(actor.Position+Vector3.up,target.Position+Vector3.up,LayersMaskController.HighPolyWithTerrainMask))
            {
                since=Time.time;
                origin=target.Position;
                observer=actor.Position;
                heardBefore=false;
                return;
            }
            if (heard!=null && heard.TimeSincePositionUpdated < Time.time-since && !heardBefore)
            {
                record("lot3-stationary-heard",actor.ProfileId,new {target=target.ProfileId,
                    sound=heard.SoundType.ToString(),age=heard.TimeSincePositionUpdated,sourceAge=Time.time-lastSourceSound});
                heardBefore=true;
            }
            if (Time.time-since<3.2f) return;
            record("lot3-stationary-contact",actor.ProfileId,new {target=target.ProfileId,seconds=Time.time-since,
                distance=toward.magnitude,behind=Vector3.Dot(actor.LookDirection,toward.normalized),heardBefore,
                isolatedEmitter=isolate,mutedEvents,sourceAge=Time.time-lastSourceSound});
            since=Time.time;
            stage=2;
            isolateEmitter=false;
            BotManagerComponent.Instance.BotHearing.PlayAISound(target.ProfileId,SAINSoundType.FootStep,target.Position,35f,1f);
        }
        else if (stage==2 && heard!=null && heard.TimeSincePositionUpdated<=Time.time-since+.03f)
        {
            record("lot3-stationary-control",actor.ProfileId,new {target=target.ProfileId,sound=heard.SoundType.ToString(),
                delay=Time.time-since,heardBefore});
            stage=3;
        }
    }

    private static bool PlaceBehind(Player observer,Player target)
    {
        var facing=Vector3.ProjectOnPlane(observer.LookDirection,Vector3.up).normalized;
        if (facing.sqrMagnitude<.9f) return false;
        foreach (float angle in new[] {0f,-30f,30f,-50f,50f})
        {
            var behind=Quaternion.Euler(0,angle,0)*-facing;
            if (!NavMesh.SamplePosition(observer.Position+behind*2.2f,out var floor,.45f,NavMesh.AllAreas)) continue;
            var delta=floor.position-observer.Position;
            if (Mathf.Abs(delta.y)>.35f || delta.magnitude<1.6f || delta.magnitude>2.8f ||
                Vector3.Dot(delta.normalized,facing)>-.55f ||
                Physics.Linecast(observer.Position+Vector3.up,floor.position+Vector3.up,LayersMaskController.HighPolyWithTerrainMask)) continue;
            target.Teleport(floor.position+Vector3.up*.03f);
            return true;
        }
        return false;
    }

    private static void FaceAway(Player observer,Player target)
    {
        var away=observer.Position-target.Position;
        observer.Rotation=new Vector2(Mathf.Atan2(away.x,away.z)*Mathf.Rad2Deg,0f);
    }
}
