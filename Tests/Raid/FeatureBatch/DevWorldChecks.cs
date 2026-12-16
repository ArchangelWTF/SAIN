using System;
using System.Linq;
using System.Reflection;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
using SAIN;
using SAIN.Components;
using SAIN.Models.Enums;
using SAIN.SAINComponent.Classes.WeaponFunction;
using SAIN.SAINComponent.SubComponents.CoverFinder;
using UnityEngine;

namespace PortBaseline;

// Each check uses the installed game types. Temporary geometry is isolated
// above the map or disabled in the same frame before ordinary AI resumes.
internal sealed class DevWorldChecks
{
    private int episode = -1;
    private bool inventory, recoil, foliage, lane, explosion;
    private float next;
    private bool throwerPlaced;

    internal void Tick(int index,GameWorld world,Player actor,Player other,Action<string,string,object> record)
    {
        if (episode != index)
        {
            episode = index;
            inventory = recoil = foliage = lane = explosion = throwerPlaced = false;
            next = 0;
        }
        if (actor == null || other == null || Time.time < next ||
            !SAINEnableClass.GetSAIN(actor.ProfileId,out var bot) ||
            !FactoryDoorTrial.HoldOnlyLotOpponent(world,actor,other)) return;
        next = Time.time + .6f;
        other.AIData.BotOwner.ShootData.BlockFor(.8f);
        if (!inventory) { inventory=true; Grenades(bot,record); }
        if (!recoil && actor.HandsController is Player.FirearmController gun)
        {
            recoil = true;
            RecoilTiming(bot,gun.Item,record);
        }
        if (!foliage) { foliage=true; CoverVolumes(bot,record); }
        if (!explosion)
        {
            if (!throwerPlaced)
            {
                throwerPlaced = DevDecisionConsumerTrial.HideOpponent(other,actor,record);
                return;
            }
            bot.EnemyController.RemoveEnemy(other.ProfileId);
            var cfg=SAINPlugin.LoadedPreset.GlobalSettings.General;
            var point=actor.Position + Vector3.right * 5f;
            var controller=BotManagerComponent.Instance.GrenadeController;
            var native=AccessTools.Method(controller.GetType(),"RegisterGrenadeExplosionForSAINBots");
            bool unknown=bot.EnemyController.GetEnemy(other.ProfileId,false)==null;
            native.Invoke(controller,new object[]{point,other,other.ProfileId,200f});
            var known=bot.EnemyController.GetEnemy(other.ProfileId,false);
            var place=known?.KnownPlaces.LastHeardPlace;
            record("lot3-explosion-contact",bot.ProfileId,new {target=other.ProfileId,unknown,
                explosionDistance=Vector3.Distance(point,bot.Position),centerError=known==null ? -1f : Vector3.Distance(known.EnemyPosition,other.Position),
                enabled=cfg.HearNearbyThrower,visible=known?.IsVisible,sound=place?.SoundType.ToString(),
                dispersion=place==null ? -1f : Vector3.Distance(place.Position,other.Position),
                known=known!=null,heard=place!=null});
            explosion=true;
        }
        var enemy=bot.EnemyController.GetEnemy(other.ProfileId,false);
        if (!lane && enemy!=null && !enemy.IsVisible) lane=FirePort(bot,enemy,record);
    }

    private static void Grenades(BotComponent bot,Action<string,string,object> record)
    {
        var items=bot.Player.Inventory.GetPlayerItems(EPlayerItems.Equipment).OfType<ThrowWeap>().ToArray();
        var choose=AccessTools.Method(bot.Grenade.GrenadeThrowDecider.GetType(),"ChooseCarriedGrenade");
        var settings=SAINPlugin.LoadedPreset.GlobalSettings.General;
        bool saved=settings.AllowOffensiveFlash;
        try
        {
            foreach (bool allow in new[]{false,true})
            {
                settings.AllowOffensiveFlash=allow;
                foreach (var offered in items)
                {
                    var selected=choose.Invoke(bot.Grenade.GrenadeThrowDecider,new object[]{offered}) as ThrowWeap;
                    record("lot3-grenade-choice",bot.ProfileId,new { allow,offered=offered.ThrowType.ToString(),
                        selected=selected?.ThrowType.ToString(),same=ReferenceEquals(selected,offered),carried=items.Contains(selected) });
                }
            }
        }
        finally { settings.AllowOffensiveFlash=saved; }
    }

    private static void RecoilTiming(BotComponent bot,Weapon weapon,Action<string,string,object> record)
    {
        var cfg=SAINPlugin.LoadedPreset.GlobalSettings.General.TacticalLoadout;
        bool saved=cfg.FasterRifleRecovery;
        float marksman=cfg.MarksmanRecovery, sniper=cfg.SniperRecovery;
        try
        {
            var h=AccessTools.Field(typeof(Recoil),"_currentRecoilHorizAngle");
            var v=AccessTools.Field(typeof(Recoil),"_currentRecoilVertAngle");
            float Sample(bool enabled)
            {
                cfg.FasterRifleRecovery=enabled;
                // Use a private instance on this real PMC so the comparison does
                // not disturb the actual aim or advance the same recoil twice.
                var test=new Recoil(bot);
                AccessTools.Field(typeof(Recoil),"_recoilFinished").SetValue(test,false);
                AccessTools.Field(typeof(Recoil),"_shotWeapon").SetValue(test,weapon);
                AccessTools.Field(typeof(Recoil),"_lastDecay").SetValue(test,Time.timeAsDouble-.2);
                h.SetValue(test,-2f);
                v.SetValue(test,3f);
                test.CalcRecoilDecay();
                return (float)h.GetValue(test);
            }
            cfg.MarksmanRecovery=2f;
            cfg.SniperRecovery=3f;
            float native=Sample(false),enabled=Sample(true);
            record("lot3-rifle-recovery",bot.ProfileId,new { item=weapon.Id.ToString(),
                category=bot.Info.WeaponInfo.EWeaponClass.ToString(),native,enabled });
        }
        finally { cfg.FasterRifleRecovery=saved; cfg.MarksmanRecovery=marksman; cfg.SniperRecovery=sniper; }
    }

    private static BoxCollider Box(int mask, Vector3 center, Vector3 size)
    {
        int layer=Enumerable.Range(0,32).First(i=>(mask & (1<<i))!=0);
        var go=new GameObject("DEV isolated cover check") {layer=layer};
        go.transform.position=center;
        var collider=go.AddComponent<BoxCollider>();
        collider.size=size;
        return collider;
    }

    private static void Remove(BoxCollider box)
    {
        if (box==null) return;
        box.enabled=false;
        UnityEngine.Object.Destroy(box.gameObject);
    }

    private static void CoverVolumes(BotComponent bot,Action<string,string,object> record)
    {
        var type=typeof(CoverPoint).Assembly.GetType("SAIN.SAINComponent.SubComponents.CoverFinder.SeasonalCover",true);
        var sample=AccessTools.Method(type,"BareFoliageAt");
        var point=bot.Position + Vector3.up*160f;
        var threat=point + Vector3.right*8f;
        BoxCollider foliage=null, wall=null;
        bool Bare() => (bool)sample.Invoke(null,new object[]{point,threat});
        try
        {
            bool empty=Bare();
            foliage=Box(LayersMaskController.Foliage,point+Vector3.up,Vector3.one);
            foliage.isTrigger=true;
            Physics.SyncTransforms();
            bool leaves=Bare();
            wall=Box(LayersMaskController.HighPolyWithTerrainMask,point+Vector3.up+Vector3.right*1.5f,Vector3.one);
            Physics.SyncTransforms();
            bool solid=Bare();
            record("lot3-cover-volumes",bot.ProfileId,new {empty,leaves,solid,season=SeasonsController.Controller?.Season.ToString()});
        }
        finally { Remove(foliage); Remove(wall); }
    }

    private static bool FirePort(BotComponent bot,SAIN.SAINComponent.Classes.EnemyClasses.Enemy enemy,Action<string,string,object> record)
    {
        var check=AccessTools.Method(bot.ManualShoot.GetType(),"ClearManualLane");
        var port=bot.Transform.WeaponData.FirePort;
        foreach (var direction in new[]{Vector3.forward,Vector3.back,Vector3.left,Vector3.right})
        {
            if (Physics.Raycast(port,direction,7f,LayersMaskController.HighPolyWithTerrainMask)) continue;
            var target=port+direction*7f;
            bool Clear(EShootReason reason = EShootReason.Suppress) => (bool)check.Invoke(bot.ManualShoot,new object[]{enemy,target,reason});
            bool open=Clear();
            var wall=Box(LayersMaskController.HighPolyWithTerrainMask,port+direction*1.4f,Vector3.one*.7f);
            try
            {
                Physics.SyncTransforms();
                bool blocked=Physics.Raycast(port,direction,out var hit,7f,LayersMaskController.HighPolyWithTerrainMask) && hit.collider==wall;
                record("lot3-muzzle-lane",bot.ProfileId,new {target=enemy.EnemyProfileId,open,blocked,withWall=Clear(),blindfire=Clear(EShootReason.Blindfire),squad=Clear(EShootReason.SquadSuppressing),
                    sameFloor=Mathf.Abs((enemy.LastKnownPosition??target).y-bot.Position.y)<2.3f,visible=enemy.IsVisible});
            }
            finally { Remove(wall); }
            return true;
        }
        return false;
    }
}
