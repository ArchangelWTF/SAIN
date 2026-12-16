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
Console.WriteLine($"{checks} native maneuver roster, cached assignment and timing cases passed.");
