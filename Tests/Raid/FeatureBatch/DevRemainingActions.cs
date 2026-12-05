using System;
using System.Linq;
using EFT;
using EFT.Ballistics;
using EFT.InventoryLogic;
using HarmonyLib;
using SAIN;
using SAIN.Components;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.SubComponents.CoverFinder;
using UnityEngine;

namespace PortBaseline;

internal sealed class DevRemainingActions
{
    private int episode=-1,stage, hits;
    private float next, since, nextSupportCue;
    private bool arranged, callback, removed;
    private CoverPoint startingCover;
    private Weapon bolt,rifle;
    private Vector3 origin;

    internal void Tick(int index,string variant,GameWorld world,DevActors actors,Action<Player> protect,Action<string,string,object> record)
    {
        if (episode!=index)
        {
            episode=index; stage=hits=0; next=nextSupportCue=0; arranged=callback=removed=false;
            startingCover=null; bolt=rifle=null;
        }
        var actor=actors.Usec; var hostile=actors.Bear;
        if(stage>=9 || Time.time<next || actor==null || hostile==null ||
           !SAINEnableClass.GetSAIN(actor.ProfileId,out var bot) || !FactoryDoorTrial.HoldLotPair(world,actor,hostile,variant!="mate-treatment")) return;
        next=Time.time+.2f;
        protect(actor); protect(hostile);
        hostile.AIData.BotOwner.ShootData.BlockFor(.5f);
        actor.AIData.BotOwner.ShootData.BlockFor(.5f);
        if (variant=="short-reposition") { Reposition(bot,record); return; }
        if (!arranged)
        {
            arranged=DevContactSite.Arrange(actor,hostile,record) ||
                DevPerceptionAndDecisionTrial.Place(hostile,actor,false,5f,record);
            if (!arranged) return;
        }
        var enemy=bot.EnemyController.CheckAddEnemy(hostile);
        if (enemy==null) return;
        if(enemy.LastKnownPosition==null) Lot35DoorScenarios.Cue(bot,hostile,SAINSoundType.FootStep);
        if (variant is "indoor-pair" or "indoor-reverse") { Indoor(bot,variant=="indoor-reverse",record); return; }
        if (variant=="secondary-lane") { Secondary(world,actors,bot,protect,record); return; }
        if (stage==0 && (enemy.LastKnownPosition==null || bot.GoalEnemy!=enemy)) return;
        if (variant=="seasonal-cover")
        {
            if (Season(bot,record)) stage=9;
            return;
        }
        if (variant=="exposed-cover") Exposed(bot,hostile,record);
        if (variant=="mate-treatment") Support(world,actors,bot,protect,record);
    }

    private void Reposition(BotComponent bot,Action<string,string,object> record)
    {
        if (stage==1)
        {
            var delta=bot.Player.Position-origin;
            record("lot3-relocation-body",bot.ProfileId,new {distance=delta.magnitude,elapsed=Time.time-since,
                horizontal=Vector3.ProjectOnPlane(delta,Vector3.up).magnitude,grounded=bot.Player.MovementContext.IsGrounded});
            stage=9;
            return;
        }
        var type=typeof(BotComponent).Assembly.GetType("SAIN.SAINComponent.Classes.TacticalReposition",true);
        var method=AccessTools.Method(type,"TryMove");
        var configType=method.GetParameters()[2].ParameterType;
        var config=Activator.CreateInstance(configType);
        var before=bot.Position;
        var args=new object[]{bot,before+Vector3.right,config,null};
        bool disabled=(bool)method.Invoke(null,args);
        configType.GetProperty("Teleport").SetValue(config,true);
        args[1]=before;
        bool shortPath=(bool)method.Invoke(null,args);
        record("lot3-relocation-guard",bot.ProfileId,new {disabled,shortPath,moved=Vector3.Distance(before,bot.Position)});
        for(int i=0;i<8;i++)
        {
            args[1]=before+Quaternion.Euler(0,45*i,0)*Vector3.forward*1.65f;
            bool applied=(bool)method.Invoke(null,args);
            record("lot3-relocation-attempt",bot.ProfileId,new {applied,reason=args[3]?.ToString(),distance=Vector3.Distance(before,bot.Position)});
            if(applied)
            {
                origin=before; since=Time.time; stage=1; return;
            }
        }
        stage=9;
    }

    private void Indoor(BotComponent bot,bool reverse,Action<string,string,object> record)
    {
        var gear=bot.Player.Equipment;
        var cache=bot.PlayerComponent.Equipment;
        var held=(bot.Player.HandsController as Player.FirearmController)?.Item;
        if(stage==0)
        {
            bolt=gear.GetSlot(reverse?EquipmentSlot.SecondPrimaryWeapon:EquipmentSlot.FirstPrimaryWeapon)?.ContainedItem as Weapon;
            rifle=gear.GetSlot(reverse?EquipmentSlot.FirstPrimaryWeapon:EquipmentSlot.SecondPrimaryWeapon)?.ContainedItem as Weapon;
            if (bolt?.BoltAction!=true || rifle?.WeapClass!="assaultRifle" ||
                (reverse?cache.SecondaryWeapon:cache.PrimaryWeapon)?.Weapon!=bolt || (reverse?cache.PrimaryWeapon:cache.SecondaryWeapon)?.Weapon!=rifle) return;
            if(held!=bolt)
            {
                if(bot.BotOwner.WeaponManager.Selector.IsWeaponReady)
                    bot.BotOwner.WeaponManager.Selector.TryChangeToSlot(reverse?EquipmentSlot.SecondPrimaryWeapon:EquipmentSlot.FirstPrimaryWeapon,true);
                return;
            }
            record("lot3-indoor-inventory",bot.ProfileId,new {reverse,bolt=bolt.Id.ToString(),rifle=rifle.Id.ToString(),
                held=held.Id.ToString(),indoor=bot.Player.AIData.EnvironmentId,environment=bot.Player.Environment.ToString(),rounds=rifle.GetCurrentMagazine()?.Count});
            stage=1;
        }
        if(stage==1 && held==rifle && bot.BotOwner.WeaponManager.Selector.IsWeaponReady)
        {
            if (cache.CurrentWeaponInfo?.Weapon!=held) return;
            record("lot3-indoor-held",bot.ProfileId,new {held=held.Id.ToString(),indoor=bot.Player.AIData.EnvironmentId,environment=bot.Player.Environment.ToString(),
                cached=cache.CurrentWeaponInfo.Weapon.Id.ToString(),rounds=held.GetCurrentMagazine()?.Count});
            stage=2;
            bot.Player.InventoryController.ThrowItem(bolt,true,r=>{callback=true;removed=r.Succeed;});
        }
        if(stage==2 && callback && removed && gear.GetSlot(reverse?EquipmentSlot.SecondPrimaryWeapon:EquipmentSlot.FirstPrimaryWeapon)?.ContainedItem==null &&
           (reverse?cache.SecondaryWeapon:cache.PrimaryWeapon)==null && cache.CurrentWeaponInfo?.Weapon==rifle && held==rifle)
        {
            record("lot3-inventory-synchronized",bot.ProfileId,new {dropped=bolt.Id.ToString(),slotEmpty=true,cacheEmpty=true,
                current=rifle.Id.ToString(),held=held?.Id.ToString(),rounds=rifle.GetCurrentMagazine()?.Count});
            stage=9;
        }
    }

    private void Secondary(GameWorld world,DevActors actors,BotComponent bot,Action<Player> protect,Action<string,string,object> record)
    {
        if (!actors.PollDoorActor(world,false,out _) || actors.DoorThird is not { } third) return;
        var primary=bot.EnemyController.GetEnemy(actors.Bear.ProfileId,false);
        if(primary==null) return;
        protect(third);
        if(stage==0)
        {
            if(!DevDecisionConsumerTrial.HideOpponent(actors.Bear,bot.Player,record) ||
               !DevPerceptionAndDecisionTrial.Place(third,bot.Player,false,6f,record)) return;
            stage=1;
        }
        var other=bot.EnemyController.CheckAddEnemy(third);
        bot.Steering.LookToPoint(third.Position+Vector3.up);
        if (primary.IsVisible || other?.IsVisible!=true || !other.CanShoot) return;
        var selected=bot.Shoot.GetEnemyToShoot(primary);
        if (selected!=other) return;
        record("lot3-visible-alternate",bot.ProfileId,new {primary=primary.EnemyProfileId,secondary=other.EnemyProfileId,
            hidden=!primary.IsVisible,visible=other.IsVisible,canShoot=other.CanShoot,selected=selected.EnemyProfileId});
        stage=9;
    }

    private static CoverPoint HoldCover(BotComponent bot)
    {
        if (bot.Cover.CoverInUse is { BotInThisCover:true } existing) return existing;
        if (!Physics.Raycast(bot.Position+Vector3.up*.35f,Vector3.down,out var hit,1f,
                             LayersMaskController.HighPolyWithTerrainMask,QueryTriggerInteraction.Ignore)) return null;
        var path=new PathData();
        path.CalcPath(bot.Position,bot.Position);
        var point=new CoverPoint(bot,hit.collider,path,bot.Position);
        AccessTools.Method(bot.Cover.GetType(),"HoldRelocationPoint").Invoke(bot.Cover,new object[]{point});
        return point.BotInThisCover ? point : null;
    }

    private void Exposed(BotComponent bot,Player hostile,Action<string,string,object> record)
    {
        if (stage==0)
        {
            startingCover=HoldCover(bot);
            if (startingCover==null) return;
            origin=bot.Position; stage=1;
            record("lot3-cover-held",bot.ProfileId,new {held=true,spotted=startingCover.Spotted});
        }
        if (stage==1 && !startingCover.Spotted && bot.Cover.CoverInUse!=startingCover) {stage=0;return;}
        if (stage<=2)
        {
            var hit=new DamageInfo{DamageType=EDamageType.Bullet,Damage=18f,DidBodyDamage=1f,Direction=(bot.Position-hostile.Position).normalized};
            bot.Cover.GetHit(hit,EBodyPart.LeftArm,1f);
            hits++;
            if (stage==2) {stage=3;since=Time.time;return;}
            if(startingCover.Spotted && !ReferenceEquals(bot.Cover.CoverInUse,startingCover))
            {
                record("lot3-cover-released",bot.ProfileId,new {hits,spotted=startingCover.Spotted,oldReleased=true});
                stage=2;
            }
        }
        if (stage==3 && (bot.Position-origin).sqrMagnitude>=1f)
        {
            record("lot3-cover-displaced",bot.ProfileId,new {hits,distance=Vector3.Distance(bot.Position,origin),
                returning=ReferenceEquals(bot.Cover.CoverInUse,startingCover),elapsed=Time.time-since});
            stage=4;
        }
        if(stage==4 && bot.Cover.CoverInUse is { BotInThisCover:true } dest && dest!=startingCover &&
           Vector3.Distance(dest.Position,origin)>1f)
        {
            record("lot3-cover-arrived",bot.ProfileId,new {distance=Vector3.Distance(dest.Position,origin),dest.Spotted});
            stage=9;
        }
    }

    private void Support(GameWorld world,DevActors actors,BotComponent bot,Action<Player> protect,Action<string,string,object> record)
    {
        if(!actors.PollDoorActor(world,true,out _) || actors.DoorAlly is not { } ally ||
           !SAINEnableClass.GetSAIN(ally.ProfileId,out var mate) || !bot.Squad.Members.ContainsKey(ally.ProfileId))return;
        protect(ally);
        var kit=mate.BotOwner.Medecine.SurgicalKit;
        if(stage>=1)
        {
            bot.Steering.LookToPoint(ally.Position+Vector3.up);
            if(Time.time>=nextSupportCue)
            {
                nextSupportCue=Time.time+2.5f;
                Lot35DoorScenarios.Cue(bot,actors.Bear,SAINSoundType.FootStep);
                var contact=bot.GoalEnemy;
                record("lot3-support-conditions",bot.ProfileId,new {visibleMate=bot.Squad.VisibleMembers.Contains(mate),
                    cover=bot.Cover.CoverInUse?.BotInThisCover,known=contact?.TimeSinceLastKnownUpdated,visible=contact?.IsVisible,
                    underFire=bot.BotOwner.Memory.IsUnderFire,suppressed=bot.Suppression.IsSuppressed,active=mate.BotOwner.Medecine.Using,
                    self=bot.Decision.CurrentSelfDecision.ToString(),kit=kit.Using,action=bot.CurrentAction?.GetType().Name});
            }
        }
        if (stage==0)
        {
            if (!DevPerceptionAndDecisionTrial.Place(ally,bot.Player,false,4f,record) ||
                !DevDecisionConsumerTrial.HideOpponent(actors.Bear,bot.Player,record))return;
            bot.Steering.LookToPoint(ally.Position+Vector3.up);
            mate.EnemyController.RemoveEnemy(actors.Bear.ProfileId);
            ally.ActiveHealthController.DestroyBodyPart(EBodyPart.LeftArm,EDamageType.Fall);
            stage=1;
        }
        if(stage==1)
        {
            bot.Steering.LookToPoint(ally.Position+Vector3.up);
            if (!bot.Squad.VisibleMembers.Contains(mate) || HoldCover(bot)==null) return;
            if(!kit.Using && kit.ShallStartUse())kit.ApplyToCurrentPart();
            if(!kit.Using)return;
            record("lot3-mate-busy",bot.ProfileId,new {mate=mate.ProfileId,usingKit=kit.Using,atCover=bot.Cover.CoverInUse?.BotInThisCover,
                distance=Vector3.Distance(bot.Position,ally.Position)});
            stage=2;
        }
        if(stage==2)
        {
            if (kit.Using) { HoldCover(bot); return; }
            record("lot3-mate-free",bot.ProfileId,new {mate=mate.ProfileId,usingKit=kit.Using});
            stage=9;
        }
    }

    private static ESeason observedSeason;
    private static bool TestSeason(ref ESeason __result) {__result=observedSeason;return false;}
    private static bool Season(BotComponent bot,Action<string,string,object> record)
    {
        if (SeasonsController.Controller==null || bot.GoalEnemy?.LastKnownPosition is not Vector3 contact) return false;
        var type=typeof(CoverPoint).Assembly.GetType("SAIN.SAINComponent.SubComponents.CoverFinder.SeasonalCover",true);
        var method=AccessTools.Method(type,"SeasonalCoverUsable");
        var getter=AccessTools.PropertyGetter(SeasonsController.Controller.GetType(),"Season");
        var patch=new Harmony("local.dev.portbaseline.season-input");
        BoxCollider Box(int mask, Vector3 pos,Vector3 size)
        {
            var obj=new GameObject("DEV isolated seasonal cover"){layer=Enumerable.Range(0,32).First(i=>(mask&(1<<i))!=0)};
            obj.transform.position=pos; var box=obj.AddComponent<BoxCollider>(); box.size=size; return box;
        }
        var center=contact+Vector3.right*1500f;
        var leaf=Box(LayersMaskController.Foliage,center+Vector3.up,Vector3.one);
        var wall=Box(LayersMaskController.HighPolyWithTerrainMask,center+Vector3.up+Vector3.left*1.5f,Vector3.one);
        leaf.isTrigger=true;
        var point=new CoverPoint(bot,wall,new PathData(),center);
        bool Query(ESeason season)
        {
            observedSeason=season;
            return (bool)method.Invoke(null,new object[]{bot,point});
        }
        try
        {
            patch.Patch(getter,prefix:new HarmonyMethod(typeof(DevRemainingActions),nameof(TestSeason)));
            wall.enabled=false;Physics.SyncTransforms();
            bool summer=Query(ESeason.Summer), fall=Query(ESeason.Autumn), late=Query(ESeason.AutumnLate),winter=Query(ESeason.Winter);
            wall.enabled=true;Physics.SyncTransforms();
            bool supported=Query(ESeason.Autumn);
            record("lot3-seasonal-decisions",bot.ProfileId,new {summer,fall,late,winter,supported,
                enabled=SAINPlugin.LoadedPreset.GlobalSettings.General.FilterSeasonalFoliage});
        }
        finally
        {
            patch.Unpatch(getter,HarmonyPatchType.Prefix,patch.Id);
            leaf.enabled=wall.enabled=false; UnityEngine.Object.Destroy(leaf.gameObject);UnityEngine.Object.Destroy(wall.gameObject);
        }
        return true;
    }
}
