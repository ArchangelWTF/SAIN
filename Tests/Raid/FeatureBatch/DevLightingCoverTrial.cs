using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using EFT;
using EFT.InventoryLogic;
using SAIN;
using SAIN.Components;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.GlobalSettings.Categories;
using UnityEngine;

namespace PortBaseline;

internal sealed partial class DevActors
{
    internal bool RequireWeaponLight { get; set; }
}

// Each counterfactual has its own clock. Both use the same live bot and real held accessory.
internal sealed class DevLightingCoverTrial
{
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private static readonly Type controller = typeof(BotComponent).Assembly.GetType("SAIN.SAINComponent.Classes.WeaponFunction.WeaponDeviceController", true);
    private static readonly MethodInfo update = controller.GetMethod("Update", Fields);
    private object enabled, disabled;
    private int episode = -1;
    private float next, nextCover, restAt;
    private bool sawAmbush, sawDevice, sawRest;

    internal static bool HasPrimaryLight(Profile p) =>
        p.Inventory.Equipment.GetSlot(EquipmentSlot.FirstPrimaryWeapon)?.ContainedItem is Weapon gun &&
        gun.Mods.Any(mod => mod.GetItemComponent<LightComponent>() != null);

    internal void Tick(int index, string scenario, GameWorld world, DevActors actors, Action<Player> protect,
        Action<string,string,object> record)
    {
        float now = Time.time;
        if (episode != index)
        {
            episode = index;
            enabled = Activator.CreateInstance(controller,true);
            disabled = Activator.CreateInstance(controller,true);
            next = nextCover = 0;
            restAt = -1;
            sawAmbush = sawDevice = sawRest = false;
        }
        if (now < next) return;
        next = now + .15f;
        var subject = actors.Usec;
        var hostile = actors.Bear;
        protect(subject);
        protect(hostile);
        if (!SAINEnableClass.GetSAIN(subject.ProfileId,out var bot) ||
            !FactoryDoorTrial.HoldLotPair(world,subject,hostile,false)) return;
        if (scenario == "light-contact")
        {
            if (bot.EnemyController.CheckAddEnemy(hostile)?.LastKnownPosition == null)
                Lot35DoorScenarios.Cue(bot,hostile,SAINSoundType.FootStep);
            if (now >= nextCover && bot.Cover?.CoverFinder is { } finder)
            {
                nextCover = now + .25f;
                var store = finder.GetType().GetField("_results",Fields).GetValue(finder);
                var work = (IList) store.GetType().GetField("_working", Fields).GetValue(store);
                record("lot2-cover-scan",subject.ProfileId,new { target=bot.GoalEnemy?.EnemyProfileId,
                    buffered=(bool)store.GetType().GetProperty("Buffered",Fields).GetValue(store),
                    searching=finder.CurrentStatus.ToString(), published=finder.CoverPoints.Select(p=>p.Collider?.GetInstanceID() ?? 0).ToArray(),
                    pending=work.Count });
            }
        }
        if (subject.HandsController is not Player.FirearmController hand || hand.Item is not Weapon weapon) return;
        var lights = weapon.Mods.Select(mod => mod.GetItemComponent<LightComponent>()).Where(light=>light!=null).ToArray();
        if (lights.Length == 0) return;
        bool rest = !bot.SAINLayersActive && bot.GoalEnemy?.IsVisible != true && subject.Velocity.magnitude <= .5f;
        if (!rest) restAt = -1;
        else if (restAt < 0) restAt = now;
        var enemy = bot.GoalEnemy;
        bool ambush = bot.SAINLayersActive && enemy != null && !enemy.IsVisible && (enemy.Seen || enemy.Heard) &&
            enemy.EnemyProfileId == hostile.ProfileId && enemy.RealDistance < 60 && enemy.TimeSinceLastKnownUpdated < 60 &&
            bot.Decision.CurrentCombatDecision != ECombatDecision.Search && subject.Velocity.magnitude < 1.2f;
        string feature = scenario == "light-rest" ? "L03" : !sawAmbush && ambush ? "L01" : "L02";
        if (feature == "L03" && (!rest || sawRest) || feature == "L02" && (sawDevice || !bot.HasEnemy)) return;
        var config = new TacticalDeviceSettings {Enabled=false,StayDark=false,RestLights=false};
        bool[] Active() => lights.Select(x=>x.IsActive).ToArray();
        int[] Modes() => lights.Select(x=>x.SelectedMode).ToArray();
        bool Call(object c) => (bool) update.Invoke(c,new object[]{bot,false,config});
        // Start from a real acknowledged ON state. Never issue movement or damage to obtain a light change.
        if (!lights.All(x=>x.IsActive))
        {
            hand.SetLightsState(lights.Select(x=>new LightsState {Id=x.Item.Id,IsActive=true,LightMode=x.SelectedMode}).ToArray());
            if (!lights.All(x=>x.IsActive)) return;
        }
        var modes = Modes();
        bool negative = Call(disabled);
        bool[] afterControl = Active();
        config.Enabled = feature == "L02";
        config.StayDark = feature == "L01";
        config.RestLights = feature == "L03";
        bool claimed = Call(enabled);
        bool[] after = Active();
        bool success = !negative && claimed && afterControl.All(x=>x) && after.All(x=>!x) && modes.SequenceEqual(Modes());
        if (!success || feature == "L03" && now-restAt <= config.RestDelay) return;
        if (feature == "L01") sawAmbush = true;
        if (feature == "L02") sawDevice = true;
        if (feature == "L03") sawRest = true;
        record("lot2-device",subject.ProfileId,new {feature,target=hostile.ProfileId, owner=bot.ProfileId,
            weapon=weapon.Id.ToString(), ids=lights.Select(x=>x.Item.Id.ToString()).ToArray(), modes, afterModes=Modes(),
            afterControl,after,claimed,negative,rest,stillFor=restAt<0?0:now-restAt,ambush,visible=enemy?.IsVisible,
            currentLayer=bot.SAINLayersActive});
    }
}
