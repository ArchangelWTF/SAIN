int checks=0;
void Check(bool ok,string detail){if(!ok)throw new Exception(detail);checks++;}
Dictionary<string,BotComponent> Team(string id,params string[] names)
{
    var s=new Squad();
    foreach(var name in names){var b=new BotComponent(name,s);b.SquadCombat=new(b,id);s.Members.Add(name,b);}
    return s.Members;
}
var t=Team("one","c","b","a");var a=t["a"];var b=t["b"];var c=t["c"];
Time.time=2;a.Squad.Assault=true;
Check(!a.SquadCombat.Decide(out var why)&&why=="maneuverStormOrDoor","Active S06 blocks a new S03");
a.Squad.Assault=false;a.IsUnderFire=true;
Check(!a.SquadCombat.Decide(out _) && Random.Draws==0,"Under fire cannot propose");
a.IsUnderFire=false;b.IsUnderFire=true;
Check(a.SquadCombat.Decide(out _) && a.SquadCombat.Role==EMode.ManeuverFlank,"Stable flanker wins ties");
a.Squad.Assault=true;
Check(b.SquadCombat.Decide(out _) && b.SquadCombat.Role==EMode.ManeuverRear,"Assigned rear can join under fire and after S06");
Check(c.SquadCombat.Decide(out _) && c.SquadCombat.Role==EMode.ManeuverFire,"Existing suppression role");
var impostor=new BotComponent("c",a.Squad);impostor.SquadCombat=new(impostor,"one");t["c"]=impostor;
Check(!impostor.SquadCombat.Decide(out _) && !c.SquadCombat.Tick(),"ID reuse in an unchanged-size team");
b.BotsGroup=new object();
Check(!b.SquadCombat.Decide(out _) && !b.SquadCombat.Tick(),"EFT group transfer");
a.SquadCombat.Spot();Time.time=7;Check(a.SquadCombat.Tick(),"Five seconds inclusive");
Time.time=7.01f;Check(!a.SquadCombat.Tick(),"Convergence ends after five seconds");
a.SquadCombat.Finish();a.Squad.Assault=false;Time.time=32;Check(!a.SquadCombat.Decide(out why)&&why=="maneuverCooldown","End cooldown 25 seconds");
Time.time=32.02f;Check(a.SquadCombat.Decide(out _),"Cooldown elapsed");
var u=Team("two","z","x","y");var x=u["x"];u["y"].Position=new(0,36);u["z"].Ammo=.32f;
Check(!x.SquadCombat.Decide(out why) && why=="maneuverNoSuppressor","3D ally distance, reserve ammo threshold");
u["z"].Ammo=.33f;Time.time=42;Check(!x.SquadCombat.Decide(out why)&&why=="maneuverCooldown","Ten-second failure cooldown");
Time.time=42.03f;Check(x.SquadCombat.Decide(out _),"One-third reserve case");
var v=Team("three","x","z");Random.Roll=1;int before=Random.Draws;
Check(!v["x"].SquadCombat.Decide(out _)&&Random.Draws==before+1,"One group draw");
Random.Roll=0;Time.time=72;Check(!v["z"].SquadCombat.Decide(out _)&&Random.Draws==before+1,"30-second failed draw stable across members");
Time.time=72.04f;Check(v["z"].SquadCombat.Decide(out _)&&Random.Draws==before+2,"New draw after 30 seconds");
var journal=GameWorldComponent.Instance;
Check(journal.Logs.Count==0,"Quiet diagnostics");
var customs=Team("customs","leader","rear","aggressive");
var lead=customs["leader"];var rear=customs["rear"];var far=customs["aggressive"];
lead.Position=new(-151.17f,1.23f,-125.54f);
rear.Position=new(-149.66f,1.29f,-121.22f);
far.Position=new(-151.39f,1f,-105.61f);far.Personality=EPersonality.Wreckless;
foreach(var bot in customs.Values)bot.GoalEnemy.LastKnownPosition=new(-133.99f,-2.47f,-202.92f);
before=Random.Draws;
Check(!lead.SquadCombat.Decide(out why)&&why=="maneuverTooFew"&&Random.Draws==before,"Customs: nearby squadmates outside their individual 80 m contact range");
rear.Position=new(-149.59f,1.3f,-125.72f);
Check(lead.SquadCombat.Decide(out _)&&lead.SquadCombat.Role==EMode.ManeuverFlank,"Recruit available member instead of the out-of-range Wreckless bot");
Check(!far.SquadCombat.Decide(out why)&&why=="maneuverNoRole","Unavailable member not reserved");
foreach(Action<BotComponent> block in new Action<BotComponent>[] {
    m=>m.GoalEnemy.LastKnownPosition=null,
    m=>m.GoalEnemy.LastKnownPosition=new(80.01f),
    m=>m.GoalEnemy.TimeSinceLastKnownUpdated=20.01f,
    m=>m.CurrentState=ESuppressionState.Heavy,
    m=>m.CurrentState=ESuppressionState.Extreme })
{
    var pair=Team("unavailable-"+checks,"one","two");
    block(pair["two"]);
    Check(!pair["one"].SquadCombat.Decide(out why)&&why=="maneuverTooFew","Member must be able to join using its own evidence");
}
var support=Team("support","one","two");
support["two"].GoalEnemy.LastKnownPosition=new(80,100);
support["two"].GoalEnemy.TimeSinceLastKnownUpdated=20;
support["two"].Personality=EPersonality.Wreckless;
support["two"].IsUnderFire=true;
Check(support["one"].SquadCombat.Decide(out _)&&support["one"].SquadCombat.Role==EMode.ManeuverFlank,"Within range under fire may support but not flank");
var absent=Team("absent","watch","move");
absent["move"].Personality=EPersonality.Wreckless;
journal.WritesActions=true;
Check(absent["watch"].SquadCombat.Decide(out _)&&journal.Logs.Single()==("move","flanker-reserved","watch"),"Record the actual assigned flanker");
Time.time+=2.99f;
Check(absent["watch"].SquadCombat.Tick(),"No abandonment before three seconds");
absent["move"].GoalEnemy.LastKnownPosition=new(95);
Time.time+=.02f;
Check(!absent["watch"].SquadCombat.Tick()&&journal.Logs.Last()==("move","flanker-absent","enemyTooFar"),"Capture late range loss");
Console.WriteLine($"{checks} native maneuver roster, cached assignment and timing cases passed.");
