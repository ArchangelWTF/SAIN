using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using EFT;
using EFT.Interactive;
using EFT.InventoryLogic;
using HarmonyLib;
using SAIN;
using SAIN.Components;
using SAIN.Models.Enums;
using SAIN.SAINComponent.Classes.Mover;
using UnityEngine;
using UnityEngine.AI;

namespace PortBaseline;

internal sealed class DevStationaryHooks
{
    private NavMeshDoorLink late,original;
    private BotDoorsController controller;
    private object carver;
    private BotPathDataManual before;
    private bool opened,observed,closed,slotSample,otherRequested,mainRequested,slotDone;
    private float next, switchAt;
    private Weapon primary,sidearm;
    private int secondaryRetries;
    private bool heldOther;

    internal void Tick(GameWorld world,Player actor,Player hostile,Action<string,string,object> record)
    {
        if (Time.time<next || !SAINEnableClass.GetSAIN(actor.ProfileId,out var bot)) return;
        next=Time.time+.2f;
        actor.AIData.BotOwner.ShootData.BlockFor(.5f);
        hostile.AIData.BotOwner.ShootData.BlockFor(.5f);
        Slots(actor,bot,record);
        Door(actor,bot,record);
    }
    private void Slots(Player actor,BotComponent bot,Action<string,string,object> record)
    {
        if (slotDone) return;
        var selector=bot.BotOwner.WeaponManager.Selector;
        if (!selector.IsWeaponReady || actor.HandsController is not Player.FirearmController gun) return;
        var eq=actor.Inventory.Equipment;
        primary=eq.GetSlot(selector._mainWeapon)?.ContainedItem as Weapon;
        sidearm=eq.GetSlot(EquipmentSlot.Holster)?.ContainedItem as Weapon;
        if (primary==null || sidearm==null) return;
        if (!slotSample && gun.Item==primary && selector.EquipmentSlot==selector._mainWeapon)
        {
            long bytes=GC.GetAllocatedBytesForCurrentThread();long start=Stopwatch.GetTimestamp();
            for(int i=0;i<64;i++) selector.ChangeToMain();
            long ticks=Stopwatch.GetTimestamp()-start;long allocated=GC.GetAllocatedBytesForCurrentThread()-bytes;
            record("primary-noop",actor.ProfileId,new {calls=64,ticks,allocated,frequency=Stopwatch.Frequency,
                slot=selector.EquipmentSlot.ToString(),heldBefore=primary.Id.ToString(),heldAfter=(actor.HandsController as Player.FirearmController)?.Item.Id.ToString()});
            slotSample=true;
        }
        if (!slotSample) return;
        if (!heldOther && gun.Item!=sidearm && Time.time>=switchAt && secondaryRetries<5)
        {
            otherRequested=selector.TryChangeToSlot(EquipmentSlot.Holster,true); secondaryRetries++; switchAt=Time.time+4;
        }
        if (!mainRequested && gun.Item==sidearm && selector.EquipmentSlot==EquipmentSlot.Holster)
        {
            heldOther=true;
            long bytes=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
            mainRequested=selector.ChangeToMain();
            long ticks=Stopwatch.GetTimestamp()-start, allocated=GC.GetAllocatedBytesForCurrentThread()-bytes;
            record("primary-return-request",actor.ProfileId,new {mainRequested,ticks,allocated,frequency=Stopwatch.Frequency,from=gun.Item.Id.ToString(),to=primary.Id.ToString()});
        }
        else if (mainRequested && gun.Item==primary && selector.EquipmentSlot==selector._mainWeapon)
        {
            record("primary-return-complete",actor.ProfileId,new {heldOther,otherRequested,held=gun.Item.Id.ToString(),slot=selector.EquipmentSlot.ToString()}); slotDone=true;
        }
    }

    private void Door(Player actor,BotComponent bot,Action<string,string,object> record)
    {
        if(closed)return;
        if(late==null)
        {
            controller=UnityEngine.Object.FindObjectOfType<BotDoorsController>();
            if(controller?._navMeshDoorLinks==null)return;
            carver=AccessTools.Property(GameWorldComponent.Instance.Doors.GetType(),"OpenLeaves").GetValue(GameWorldComponent.Instance.Doors);
            if(carver==null)return;
            original=controller._navMeshDoorLinks.Where(l=>l!=null && l.Door!=null && l.Door.GetType()==typeof(Door)
                && l.Door.DoorState==EDoorState.Shut && l.Carver_Opened!=null && (l.MidOpen-actor.Position).sqrMagnitude>16)
                .OrderBy(l=>(l.MidOpen-actor.Position).sqrMagnitude).FirstOrDefault();
            if(original==null)return;
            var mount=new GameObject("DEV late door link");
            late=mount.AddComponent<NavMeshDoorLink>();late.enabled=false;
            AccessTools.PropertySetter(typeof(NavMeshDoorLink),"Door").Invoke(late,new object[]{original.Door});
            late.MidOpen=original.MidOpen;late.Carver_Opened=original.Carver_Opened;late.Carver_Breached=original.Carver_Breached;
            controller._navMeshDoorLinks.Add(late);
            record("late-link-added",actor.ProfileId,new {door=original.Door.Id,link=late.GetInstanceID(),sceneLink=original.GetInstanceID()});
        }
        var registry=(HashSet<NavMeshDoorLink>)AccessTools.Field(carver.GetType(),"_registered").GetValue(carver);
        if(!registry.Contains(late))return;
        if(!opened)
        {
            // Use this bot and the door's real coordinates to prepare a path made before the cut.
            before=new BotPathDataManual(bot,bot.Mover);
            var begin=late.MidOpen-Vector3.right*3;
            var end=late.MidOpen+Vector3.right*3;
            before.PathCorners.Add(new BotPathCorner(begin,end,EBotCornerType.PathEnd,0));
            AccessTools.Method(carver.GetType(),"Stamp").Invoke(carver,new object[]{before,Time.time});
            original.Door.SetUser(actor);
            original.Door.Interact(new InteractionResult(EInteractionType.Open));
            opened=true;record("late-link-indexed",actor.ProfileId,new {door=original.Door.Id,link=late.GetInstanceID()});return;
        }
        var carved=(IDictionary)AccessTools.Field(carver.GetType(),"_carved").GetValue(carver);
        if(!observed && carved.Contains(late))
        {
            var method=AccessTools.Method(carver.GetType(),"CrossesNewCut");
            bool near=(bool)method.Invoke(carver,new object[]{before,late.MidOpen-Vector3.right*3,Time.time});
            if(!near)return;
            var far=new BotPathDataManual(bot,bot.Mover);
            Vector3 away=late.MidOpen+Vector3.up*100;
            far.PathCorners.Add(new BotPathCorner(away,away+Vector3.right*6,EBotCornerType.PathEnd,0));
            bool distant=(bool)method.Invoke(carver,new object[]{far,away,Time.time});
            record("live-leaf-path-check",actor.ProfileId,new {door=original.Door.Id,link=late.GetInstanceID(),near,distant,
                realPath=bot.Mover.ActivePath!=null && bot.Mover.ActivePath is BotPathDataManual active && (bool)method.Invoke(carver,new object[]{active,bot.Position,Time.time}),
                state=original.Door.DoorState.ToString(),carving=late.Carver_Opened.enabled && late.Carver_Opened.carving});
            original.Door.SetUser(actor);
            original.Door.Interact(new InteractionResult(EInteractionType.Close));observed=true;
        }
        else if(observed && original.Door.DoorState==EDoorState.Shut && !carved.Contains(late))
        {
            record("late-link-closed",actor.ProfileId,new {door=original.Door.Id,link=late.GetInstanceID(),removed=true});closed=true;
        }
    }

    internal void Clear()
    {
        if(late!=null)
        {
            controller?._navMeshDoorLinks?.Remove(late);
            UnityEngine.Object.Destroy(late.gameObject);
            late=null;
        }
    }
}
