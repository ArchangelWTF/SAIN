using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using EFT.HealthSystem;
using SAIN.Components;
using SAIN.Interop;
using SAIN.Preset.Shared.Enums;
using Satellite.Client;
using UnityEngine;

internal static class Program
{
    static int Main(string[] args)
    {
        if (args.Length != 1) throw new ArgumentException("Expected a JSON report output path.");
        var bot = new BotComponent();
        Time.realtimeSinceStartup = 500;
        Events.Tick(true);
        SainReplay.Start();
        if (!SainReplay.Connected) throw new Exception("Native subscription missing");
        SAIN.SAINPlugin.LoadedPreset.RecordEssentialTactics=false;
        if (TacticalReplayFeed.Observed) throw new Exception("Quiet mode still enables Satellite observation");
        SAIN.SAINPlugin.LoadedPreset.RecordExtendedTactics=true;
        if (!TacticalReplayFeed.Observed) throw new Exception("Extended must include essential gestures");
        SAIN.SAINPlugin.LoadedPreset.RecordExtendedTactics=false;
        SAIN.SAINPlugin.LoadedPreset.RecordEssentialTactics=true;
        bot.Start();
        var reports = new List<JsonElement>();
        void Flush()
        {
            Time.realtimeSinceStartup += .5f;
            var text = new StringBuilder("""{"t":"full","raid":true,"gestures":1,"sainReplay":1""");
            Events.Take(text);
            reports.Add(JsonDocument.Parse(text.Append('}').ToString()).RootElement.Clone());
        }
        void Step(Action change)
        {
            Time.realtimeSinceStartup += .125f;
            change();
            bot.Tick();
        }

        // The entire set of door edges fits between two marker reports.
        var door = bot.DoorTactic;
        void D(string receipt, string plan="Peek",string step="Hold") => door.Door(receipt,plan,step);
        foreach (var receipt in new[] {"door.stack.moving","door.stack.arrived","door.jumpOut","door.sprintedPast","door.stepPeek",
            "fakeNade.putAway","door.hold.stay","door.hold.reposition","door.resumeArmed","door.resume","trick.cancelledOnSound",
            "emergencyRetreat.arrived","emergencyRetreat.hold"}) Step(()=>D(receipt));
        Step(()=>D("door.jumpOut"));
        Step(()=>bot.Player.IsGrounded=false);
        Step(()=>bot.Player.IsGrounded=true);
        Step(()=>bot.Receipt("M12","jump accepted"));
        Step(()=>bot.Player.IsGrounded=false);
        Step(()=>bot.Player.IsGrounded=true);
        foreach (string type in new[] {"fakeStim","fakeHeal"})
        {
            Step(()=>D(type+".started"));
            Step(()=>D("fakeMedical.returnedUnspent"));
        }
        foreach (string origin in new[] {"Rat","search"})
        {
            Step(()=>D("door.start."+origin+".Clear","Clear","MoveToStack"));
            if (origin != "search") Step(()=>D("door.clear.projectileObserved","Clear","ClearWait"));
            Step(()=>D("door.clear.entered","Clear","ClearDash"));
            Step(()=>D("door.end.Clear.done","Clear"));
        }
        Step(()=>D("reservation.acquired"));
        foreach (string plan in new[] {"Ambush","RearGuard","Overwatch"})
        {
            Step(()=>D("step.Hold",plan));
            Step(()=>D("step.Hold",plan));
            Step(()=>D("door.end."+plan+".done",plan));
        }
        Step(()=>D("reservation.released"));
        Flush();

        foreach (var (feature,receipt) in new (string,string)[] {
            ("C16","left cover"),("D15","breach observed"),("D15","entry crossed"),("M02","stop observed"),
            ("M03","reached firing opening"),("M04","tilt observed"),("M05","pursuit observed"),("M06","first shot"),("M08","step observed"),
            ("M11","direction changed"),("M13","moving to new cover"),("M13","holding new cover"),
            ("M13","hold completed"),("M14","magazine animation"),("M14","peek exposed"),("S07","waiting on squad shot"),
            ("S07","stepping clear"),("S08","withheld for squadmate"),("W04","dropped mag-42"),("W11","completed mag-42 picked up")})
            Step(()=>bot.Receipt(feature,receipt));
        Step(()=>SAIN.Interop.SAINExternal.RecordTacticalMagazine("bot-A","Replay bot","mag-42","queued",true,12,3,45,UnityEngine.Time.realtimeSinceStartup));
        Step(()=>SAIN.Interop.SAINExternal.RecordTacticalMagazine("bot-A","Replay bot","mag-42","completed",false,0,0,0,UnityEngine.Time.realtimeSinceStartup));
        foreach (var (feature,receipt) in new (string,string)[] {("W02","sidearm ready empty"),("W02","sidearm ready"),
            ("W03","returned from holster"),("W03","primary ready"),("W05","range weapon ready"),("W08","devices on"),("W08","devices dark")})
            Step(()=>bot.ReplayExecution(feature,receipt));
        foreach (string mode in new[] {"Crossfire","Squad maneuver"})
            Step(()=> {bot.SquadCombat.ReplayTargetInSight=true;bot.SquadCombat.Action="SAIN:Action:"+mode+":In position"; bot.ReplaySquadShot();});
        foreach (string phase in new[] {"quiet-search","silent-search","quiet-search","search-check-position-empty"})
            Step(()=>bot.Search.SearchEvent(phase));
        Step(()=>bot.Decision.CurrentCombatDecision=ECombatDecision.AvoidGrenade);
        Step(()=>bot.Player.IsInPronePose=true);
        Step(()=>bot.Grenade.Movement="SAIN:Action:Grenade reaction:Moving away from grenade");
        Step(()=>bot.Grenade.Movement="SAIN:Action:Grenade escape:Moving to squad escape point");
        Step(()=>bot.Grenade.Separating=true);
        Step(()=>bot.Cover.FacingContactWhileWalking=true);
        Step(()=>bot.AimDownSightsController.SightsLoweredWhileMoving=true);
        Step(()=> {bot.Decision.CurrentSquadDecision=ESquadDecision.HoldPositions; bot.Squad.Action="SAIN:Action:Squad rearguard:Holding position";});
        Step(()=> {bot.Decision.ExecutedAvoidance=true;bot.Decision.ReplayAvoidanceTarget="enemy-A";
            bot.Decision.AvoidanceReason="valuable-cargo";bot.Decision.CurrentCombatDecision=ECombatDecision.Freeze;});
        Step(()=> {bot.Decision.AvoidanceReason="outnumbered";bot.Decision.CurrentCombatDecision=ECombatDecision.SeekCover;});
        bot.Decision.ExecutedAvoidance=false;bot.Tick();
        bot.Decision.AvoidanceReason="withdrawal-resumed";bot.Decision.ExecutedAvoidance=true;bot.Tick();
        Flush();

        Step(()=>bot.Grenade.GasVariant="CS"); Step(()=>bot.Grenade.GasVariant=null);
        Step(()=>bot.Flashed.IsFlashed=true); Step(()=>bot.Flashed.IsFlashed=false);
        Step(()=>bot.BotOwner.Stimulators.Using=true); Step(()=>bot.BotOwner.Stimulators.Using=false);
        var aid=bot.BotOwner.FirstAid;
        foreach (Type injury in new[]{typeof(IHeavyBleeding),typeof(ILightBleeding),typeof(IFracture),null})
        {
            Step(()=> {if(injury!=null)bot.Player.Effects.Add(injury);aid.Using=true;aid._bodyPartToHeal=EBodyPart.Arm;});
            Step(()=> {bot.Player.Effects.Clear();aid.Using=false;});
        }
        var kit=bot.BotOwner.SurgicalKit;
        foreach(string finish in new[]{"healed","threat","hit","cancelled"})
        {
            Step(()=> {bot.Player.Destroyed=true;kit.Using=true;kit._lastIsCanceled=false;kit._bodyPartToHeal=EBodyPart.Leg;});
            Step(()=> {
                if (finish=="threat" || finish=="hit")
                {
                    bot.Medical.TimeSinceShot=finish=="hit"?0:5;
                    bot.Receipt("H02","interrupted unsafe surgery");
                }
                bot.BotOwner.IsWeaponReady=false;
                kit.Using=false;kit._lastIsCanceled=finish!="healed";bot.Player.Destroyed=finish!="healed";
            });
            Step(()=>bot.BotOwner.IsWeaponReady=true);
        }
        Flush();

        // Invalid orders, rejected draws, private events and signals after disposal must add nothing.
        bot.Receipt("M12","jump accepted");bot.Receipt("M06","burst accepted");bot.Receipt("W02","declined");
        door.Door("fakeNade.putAwayRefused");
        World.BrainsOff=true;bot.Receipt("M06","first shot");World.BrainsOff=false;
        bot.End();door.Door("door.jumpOut");
        Flush();
        if (reports[^1].TryGetProperty("ev",out _)) throw new Exception("Spurious execution");
        Events.Tick(false);
        if (SainReplay.Connected || TacticalReplayFeed.Observed) throw new Exception("Leaked subscription");
        Events.Tick(true);bot.ProfileId="bot-B";bot.Start();
        Step(()=>bot.Receipt("M06","first shot"));bot.End();Flush();Events.Tick(false);
        // A bot can outlive the last sample. Flush its last edges into the outgoing raid.
        Events.Tick(true);bot.Grenade.GasVariant="CS";bot.Start();bot.Tick();
        Events.Tick(false);bot.End();
        var tail = new StringBuilder("""{"raid":false""");
        Events.Take(tail);
        using var last = JsonDocument.Parse(tail.Append('}').ToString());
        var edges = last.RootElement.GetProperty("ev");
        if (edges.GetArrayLength() < 2 || !edges.EnumerateArray().Any(e =>
            e.GetProperty("k").GetString()=="sain.activity" && !e.GetProperty("d").GetProperty("active").GetBoolean()))
            throw new Exception("Unclosed activity at raid exit");
        File.WriteAllText(args[0],JsonSerializer.Serialize(reports));
        var rec = Path.ChangeExtension(args[0],".rec");
        using (var writer = File.CreateText(rec))
            foreach (var report in reports.GetRange(0,reports.Count-1))
                Satellite.Server.ReplayFile.Append(writer,750L+report.GetProperty("clk").GetInt64(),report.GetRawText());
        Satellite.Server.ReplayFile.Pack(rec);
        Events.Tick(true);
        var when = Time.realtimeSinceStartup;
        void Mark(string actor, string phase, bool positioned) =>
            SAINExternal.RecordTacticalMagazine(actor,actor,"shared-mag",phase,positioned,17,5,21,when);
        Mark("one","queued",true);
        Mark("one","failed",false);
        SainReplay.InventoryAdded("two","second","other-item",when);
        SainReplay.InventoryAdded("two","second","shared-mag",when);
        Mark("one","completed",false);
        SainReplay.InventoryAdded("two","second","shared-mag",when);
        var buffer = new StringBuilder("{\"raid\":true");
        Events.Take(buffer);
        using var magReport = JsonDocument.Parse(buffer.Append('}').ToString());
        var magRows = magReport.RootElement.GetProperty("ev").EnumerateArray().ToArray();
        if (magRows.Length != 3 || magRows[2].GetProperty("p").GetString() != "two") throw new Exception("Magazine collector or stale callback");
        var states = new[]{"queued","failed","completed"};
        for (int i=0;i<states.Length;i++)
        {
            var data=magRows[i].GetProperty("d");
            if (data.GetProperty("st").GetString()!=states[i] ||
                !data.GetProperty("at").EnumerateArray().Select(n=>n.GetSingle()).SequenceEqual(new float[]{17,21,5}))
                throw new Exception("Magazine marker position or stage");
        }
        Events.Tick(false);
        var offlineBot = new BotComponent { DiagnosticJournal = new Journal() };
        offlineBot.Start();
        offlineBot.Receipt("M06", "first shot");
        offlineBot.End();
        if (TacticalReplayFeed.Observed || offlineBot.DiagnosticJournal.Writes == 0)
            throw new Exception("The debug file must observe confirmed gestures without a Satellite reader");
        return 0;
    }
}
