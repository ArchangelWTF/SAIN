using System;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using EFT;
using EFT.InventoryLogic;
using SAIN;
using SAIN.Components;
using SAIN.SAINComponent;
using SAIN.Preset.Shared.GlobalSettings;
using SAIN.Preset;
using UnityEngine;

namespace PortBaseline;

// Test-only participants. The synthetic failure is confined to this private list.
internal sealed class DevNativeContracts
{
    private int completed=-1;
    private sealed class Counter(BotComponent bot) : BotBase(bot)
    {
        internal int Calls;
        internal int ChangeNotifications;
        internal bool LastJumpPermission;
        public override void ManualUpdate() => Calls++;
        protected override void UpdatePresetSettings(SAINPresetClass preset)
        {
            ChangeNotifications++;
            LastJumpPermission=preset.GlobalSettings.Move.JUMP_TOGGLE;
        }
    }
    private sealed class FaultProbe(BotComponent bot) : BotBase(bot)
    {
        internal int Calls;
        public override void ManualUpdate() { Calls++; throw new InvalidOperationException("DEV C08 fixture"); }
    }

    internal void Run(int episode,BotComponent bot,BotComponent other,Action<string,string,object> record)
    {
        if (completed==episode || bot==null || other==null || bot.IsDead || other.IsDead) return;
        completed=episode;
        var target=other.ProfileId;
        try
        {
            Voice(bot, record);
            CarriedGrenades(bot, record);
            bool nan=bot.Mover.CanGoToPoint(new Vector3(float.NaN,0,0),out var route);
            bool infinity=bot.Mover.CanGoToPoint(bot.Position,out var badRange,true,float.PositiveInfinity);
            bool valid=bot.Mover.CanGoToPoint(bot.Position+bot.Player.Transform.forward*1.5f,out var validPath);
            record("lot3-live-validity",bot.ProfileId,new {target,invalidRejected=!nan && route==null,
                rangeRejected=!infinity && badRange==null,validPath=valid && validPath!=null});
            var tick=typeof(BotComponent).GetMethod("TickClassGroup",BindingFlags.NonPublic|BindingFlags.Instance);
            var fault=new FaultProbe(bot);
            var healthy=new Counter(bot);
            var secondFault=new FaultProbe(other);
            var first=new List<IBotClass>{fault,healthy};
            var second=new List<IBotClass>{secondFault,new Counter(other)};
            float start=Time.time;
            foreach(float elapsed in new[]{0f,1f,5.1f,10.2f,16f}) tick.Invoke(bot,new object[]{first,start+elapsed});
            tick.Invoke(other,new object[]{second,start+16f});
            record("lot3-live-isolation",bot.ProfileId,new {target,focusedFailures=fault.Calls,healthyTicks=healthy.Calls,
                secondActorCalls=secondFault.Calls,expectedFailures=3});
            var selected=SAINPlugin.LoadedPreset;
            var existing=GlobalSettingsClass.Instance;
            bool original=selected.GlobalSettings.Move.JUMP_TOGGLE;
            var permission=typeof(SAINPlugin).Assembly.GetType("SAIN.TacticalPresetPermissions",true)
                .GetProperty("Jump",BindingFlags.Static|BindingFlags.NonPublic);
            var reloadPreset=typeof(SAINPlugin).Assembly.GetType("SAIN.Plugin.PresetHandler",true)
                .GetMethod("UpdateExistingBots", BindingFlags.Static|BindingFlags.Public);
            try
            {
                healthy.Init();
                var preview=new GlobalSettingsClass();
                preview.Move.JUMP_TOGGLE=!original;
                bool selectedUsed=(bool)permission.GetValue(null)==original;
                selected.GlobalSettings.Move.JUMP_TOGGLE=!original;
                reloadPreset.Invoke(null,null);
                bool changeVisible=(bool)permission.GetValue(null)==!original;
                record("lot3-live-preset",bot.ProfileId,new {target,name=selected.Info.Name,selectedUsed,changeVisible,
                    singletonWasPreview=ReferenceEquals(GlobalSettingsClass.Instance,preview),
                    receivedUpdate=healthy.ChangeNotifications==1 && healthy.LastJumpPermission==!original});
            }
            finally
            {
                healthy.Dispose();
                selected.GlobalSettings.Move.JUMP_TOGGLE=original;
                GlobalSettingsClass.Instance=existing;
                reloadPreset.Invoke(null,null);
            }
        }
        catch(Exception ex) { record("lot3-native-contract-error",bot.ProfileId,new {target,error=ex.GetBaseException().Message}); }
    }

    private static void Voice(BotComponent bot, Action<string,string,object> record)
    {
        var settings=SAINPlugin.LoadedPreset.GlobalSettings.General;
        var allow=bot.Talk.GetType().GetProperty("AllowSquadCallouts",BindingFlags.Instance|BindingFlags.NonPublic);
        bool saved=settings.TacticalSquadCallouts;
        try
        {
            settings.TacticalSquadCallouts=false;
            bool muted=!(bool)allow.GetValue(bot.Talk) && !bot.Talk.GroupSay(EPhraseTrigger.OnFirstContact,chance:100);
            bool speakingBefore=bot.Player.Speaker.Speaking;
            bot.Player.Say(EPhraseTrigger.OnBeingHurt,demand:true);
            bool speakingAfter=bot.Player.Speaker.Speaking;
            settings.TacticalSquadCallouts=true;
            record("lot3-live-voice",bot.ProfileId,new {muted, speakingBefore, speakingAfter,
                enabled=(bool)allow.GetValue(bot.Talk)});
        }
        finally { settings.TacticalSquadCallouts=saved; }
    }

    private static void CarriedGrenades(BotComponent bot, Action<string,string,object> record)
    {
        var settings=SAINPlugin.LoadedPreset.GlobalSettings.General;
        var decider=bot.Grenade.GrenadeThrowDecider;
        var choose=decider.GetType().GetMethod("ChooseCarriedGrenade",BindingFlags.NonPublic|BindingFlags.Instance);
        var inventory=bot.Player.Inventory.GetPlayerItems(EPlayerItems.Equipment).OfType<ThrowWeap>().ToArray();
        bool saved=settings.AllowOffensiveFlash;
        try
        {
            foreach (bool allowFlash in new[]{false,true})
            {
                settings.AllowOffensiveFlash=allowFlash;
                var choice=choose.Invoke(decider,new object[]{null}) as ThrowWeap;
                record("lot3-carried-grenade",bot.ProfileId,new {allowFlash,count=inventory.Length,
                    carried=choice!=null && inventory.Contains(choice),kind=choice?.ThrowType.ToString(),
                    item=choice?.Id.ToString(),types=inventory.Select(item=>item.ThrowType.ToString()).ToArray()});
            }
        }
        finally { settings.AllowOffensiveFlash=saved; }
    }
}
