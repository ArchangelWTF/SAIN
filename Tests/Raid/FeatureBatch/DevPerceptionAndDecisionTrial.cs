using System;
using System.Reflection;
using EFT;
using SAIN;
using SAIN.Components;
using SAIN.Components.PlayerComponentSpace;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;
using UnityEngine.AI;

namespace PortBaseline;

// Compiled into the DEV fixture only. Sample the live listener and its actual target twice in the same frame.
internal sealed class DevPerceptionAndDecisionTrial
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private int episode = -1;
    private float next;
    private bool decisions, hearing, sight, moved, sightControl;

    internal void Tick(int current, string variant, GameWorld world, Player actor, Player other, float age,
        Action<string,string,object> record)
    {
        if (episode != current)
        {
            episode = current;
            next = 0;
            decisions = hearing = sight = moved = sightControl = false;
        }
        float now = Time.realtimeSinceStartup;
        if (now < next || !SAINEnableClass.GetSAIN(actor.ProfileId, out var bot) || bot.IsDead ||
            !FactoryDoorTrial.HoldOnlyLotOpponent(world, actor, other)) return;
        next = now + .45f;
        var enemy = bot.GoalEnemy;
        if (!moved && age > 2f)
            moved = Place(other, actor, false, 9f, record);
        if (enemy?.EnemyProfileId != other.ProfileId || enemy.KnownPlaces.LastKnownPlace == null)
        {
            bot.Steering.LookToPoint(other.Position + Vector3.up);
            return;
        }
        float distance = Vector3.Distance(actor.Position, other.Position);
        if (!decisions)
        {
            decisions = SampleDecision(bot,enemy,record);
        }
        if (variant == "contact-pair")
        {
            if (!hearing && distance > 4f)
                hearing = Gunfire(bot,enemy,distance,record);
            if (!sightControl && enemy.RealDistance >= 6f)
            {
                Sight(bot,enemy,record);
                sightControl = true;
            }
            if (age > 8f && !sight)
            {
                if (distance > 2.85f) Place(other,actor,false,2.1f,record);
                else if (enemy.RealDistance < 3f) sight = Sight(bot,enemy,record);
            }
        }
        else if (!hearing)
        {
            float dy = Mathf.Abs(other.Position.y-actor.Position.y);
            if (dy < 5.5f || enemy.InLineOfSight)
            {
                if (now >= nextFloorSite) { nextFloorSite = now + 3; Place(other,actor,true,0,record); }
            }
            else hearing = Floors(bot,enemy,distance,dy,record);
        }
    }

    private float nextFloorSite;

    internal static bool Place(Player other, Player actor, bool floor, float radius, Action<string,string,object> record)
    {
        var origin = actor.Position;
        for (int ring=0;ring<(floor?6:1);ring++)
            for (int i=0;i<16;i++)
            {
                float a=i*Mathf.PI/8;
                var axis=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                var raw = origin + axis*(floor?2+ring*3:radius);
                for(int level=0;level<(floor?4:1);level++)
                {
                    var probe=raw+Vector3.up*(floor?(level%2==0?1:-1)*(6+level/2*3):0);
                    if(!NavMesh.SamplePosition(probe,out var hit,1.35f,NavMesh.AllAreas)) continue;
                    float height=Mathf.Abs(hit.position.y-origin.y);
                    if (floor ? height<5.55f : height>.7f || Mathf.Abs(Vector3.Distance(origin,hit.position)-radius)>.55f) continue;
                    bool blocked=Physics.Linecast(origin+Vector3.up*1.5f,hit.position+Vector3.up*1.5f,LayersMaskController.HighPolyWithTerrainMask);
                    if(blocked!=floor) continue;
                    other.Teleport(hit.position+Vector3.up*.03f);
                    record("lot2-place",actor.ProfileId,new {target=other.ProfileId,floor,height,distance=Vector3.Distance(origin,hit.position)});
                    return true;
                }
            }
        return false;
    }

    private static bool SampleDecision(BotComponent bot,Enemy enemy,Action<string,string,object> record)
    {
        var general=SAINPlugin.LoadedPreset.GlobalSettings.General;
        var loadout=general.TacticalLoadout;
        var fear=general.TacticalFear;
        var decider=bot.Decision.EnemyDecisions;
        var capture=decider.GetType().GetMethod("CaptureCombatContact",Instance);
        var args=new object[]{enemy,bot.EnemyController.KnownEnemies,bot.Info.PersonalitySettings.General.GetContactTacticAggression(bot.Info.Personality)};
        var person=bot.Info.Personality;
        bool hasBase=fear.Base.TryGetValue(person,out double previousBase);
        bool loadOn=loadout.Enabled,fearOn=fear.Enabled;
        object observed,neutral,calibrated;
        try
        {
            observed=capture.Invoke(decider,args);
            loadout.Enabled=fear.Enabled=false;
            neutral=capture.Invoke(decider,args);
            loadout.Enabled=fear.Enabled=true;
            fear.Base[person]=.5;
            calibrated=capture.Invoke(decider,args);
        }
        finally
        {
            if(hasBase) fear.Base[person]=previousBase; else fear.Base.Remove(person);
            loadout.Enabled=loadOn;
            fear.Enabled=fearOn;
        }
        double Get(object frame,string name)=>(double)frame.GetType().GetField(name,Instance).GetValue(frame);
        var weapon=bot.BotOwner.WeaponManager.ShootController?.Item;
        var mag=weapon?.GetCurrentMagazine();
        record("lot2-contact",bot.ProfileId,new {target=enemy.EnemyProfileId,weapon=weapon?.Id.ToString(),weaponClass=bot.Info.WeaponInfo.EWeaponClass.ToString(),
            chamber=weapon?.ChamberAmmoCount,magRounds=mag?.Count,capacity=mag?.MaxCount,barrelOnly=weapon?.ReloadMode==EFT.InventoryLogic.Weapon.EReloadMode.OnlyBarrel,
            personality=person.ToString(),health=Get(observed,"Health"),ammo=Get(observed,"Ammo"),fear=Get(observed,"Fear"),
            fearOff=Get(neutral,"Fear"),fearCalibrated=Get(calibrated,"Fear"),close=Get(observed,"Cqb"),far=Get(observed,"Long"),
            range=Get(observed,"IdealRange"),neutralClose=Get(neutral,"Cqb"),neutralFar=Get(neutral,"Long"),neutralRange=Get(neutral,"IdealRange")});
        return true;
    }

    private static AISoundData Shot(BotComponent bot,Enemy enemy,float distance,float range) =>
        new(new SoundEvent(SAINSoundType.Shot,enemy.EnemyPlayer.Position,enemy.EnemyPlayerComponent,range,1,343),bot,distance,enemy);

    private static bool Gunfire(BotComponent bot,Enemy enemy,float distance,Action<string,string,object> record)
    {
        var hearing=bot.Hearing;
        var settings=SAINPlugin.LoadedPreset.GlobalSettings.Hearing;
        var sound=Shot(bot,enemy,distance,1000);
        if(!hearing.HearingAnalysis.CheckIfSoundHeard(sound)) return false;
        var search=bot.Info.PersonalitySettings.Search;
        var react=hearing.GetType().GetMethod("ReactToGunshot",Instance);
        bool React()=>(bool)react.Invoke(hearing,new object[]{sound});
        float oldNear=search.AudioStraightDistanceToIgnore;
        bool oldChase=search.WillChaseDistantGunshots,oldSearch=settings.AllowDistantGunfireSearch;
        try
        {
            search.WillChaseDistantGunshots=true;
            settings.AllowDistantGunfireSearch=false;
            search.AudioStraightDistanceToIgnore=distance+1;
            bool near=React();
            search.AudioStraightDistanceToIgnore=distance-1;
            bool far=React();
            settings.AllowDistantGunfireSearch=true;
            bool first=React(), repeat=React();
            record("lot2-gunfire",bot.ProfileId,new {target=enemy.EnemyProfileId,distance,near,far,first,repeat});
            return near && !far && first && !repeat;
        }
        finally {search.AudioStraightDistanceToIgnore=oldNear;search.WillChaseDistantGunshots=oldChase;settings.AllowDistantGunfireSearch=oldSearch;}
    }

    private static bool Sight(BotComponent bot,Enemy enemy,Action<string,string,object> record)
    {
        var setting=SAINPlugin.LoadedPreset.GlobalSettings.Look.VisionSpeed.CloseDetection;
        bool saved=setting.Enabled;
        try
        {
            setting.Enabled=false;
            float off=EnemyGainSightClass.GetGainSightModifier(enemy);
            setting.Enabled=true;
            float on=EnemyGainSightClass.GetGainSightModifier(enemy);
            record("lot2-sight",bot.ProfileId,new {target=enemy.EnemyProfileId,distance=enemy.RealDistance,off,on});
            return on<off-.000001f;
        }
        finally {setting.Enabled=saved;}
    }

    private static bool Floors(BotComponent bot,Enemy enemy,float distance,float height,Action<string,string,object> record)
    {
        var floors=SAINPlugin.LoadedPreset.GlobalSettings.Hearing.FloorHearing;
        bool saved=floors.Enabled;
        float Threshold()
        {
            float lo=0, hi=1500;
            if(!bot.Hearing.HearingAnalysis.CheckIfSoundHeard(Shot(bot,enemy,distance,hi))) return -1;
            for(int i=0;i<18;i++)
            {
                float mid=(hi+lo)/2;
                if(bot.Hearing.HearingAnalysis.CheckIfSoundHeard(Shot(bot,enemy,distance,mid))) hi=mid; else lo=mid;
            }
            return hi;
        }
        try
        {
            floors.Enabled=false;
            float off=Threshold();
            floors.Enabled=true;
            float on=Threshold();
            record("lot2-floor",bot.ProfileId,new {target=enemy.EnemyProfileId,distance,height,los=enemy.InLineOfSight,
                indoors=bot.Memory.Location.IsIndoors || bot.Player.Environment==EnvironmentType.Indoor,off,on,multiplier=floors.SeveralFloorsGunfire});
            return off>0 && on>off+.01f;
        }
        finally {floors.Enabled=saved;}
    }
}
