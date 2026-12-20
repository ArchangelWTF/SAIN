using SAIN.Classes;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.Decision;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.Classes.WeaponFunction;
using UnityEngine;

int checks=0;
void Check(bool ok,string label) { if (!ok) throw new Exception(label); checks++; }
var e = new Enemy();
var d = new EnemyDecisionClass();
var b = d.Bot;
Time.time = 10;
e.Seen = false;
Check(!d.Select(e), "do not reveal an unseen post");
e.Seen = true;
b.IsPMC = false;
Check(!d.Select(e), "scav unchanged");
b.IsPMC = true;
b.Shortcut = true;
Check(d.Select(e) && d.MoveForPost(e) && b.Route == null, "reject a crossing segment");
b.Shortcut = false;
Physics.Blocked = true;
Time.time += .2f;
Check(d.MoveForPost(e) && b.Route == null, "reject a hidden endpoint");
Physics.Blocked = false;
Time.time += .2f;
Check(d.MoveForPost(e) && b.Route != null, "reposition along a clear route");
var route=b.Route;
Time.time += .8f;
Check(d.Select(e) && d.MoveForPost(e) && b.Route==route && b.Queries==3, "retain a valid route");
b.Using=true;
Check(!d.MoveForPost(e) && b.Route == null && !d.Select(e), "yield to medical care");
b.Using=false;
Check(d.Select(e) && d.MoveForPost(e) && b.Route != null, "resume when safe");
b.Pressure=true;
Check(!d.MoveForPost(e) && b.Route == null, "interrupt on incoming danger");
b.Pressure=false;
Time.time+=.3f;
Check(d.Select(e) && d.MoveForPost(e), "second route");
e.IsVisible=true;
e.VisibleStartTime=e.TimeLastSeen=Time.time;
e.CanShoot=true;
Check(!d.MoveForPost(e) && b.Route==null && !d.Select(e), "yield when the post reappears");
e.IsVisible=false;
b=new Scene();
d=new EnemyDecisionClass { Bot=b };
Physics.Blocked=true;
for (int i=0;i<13;i++)
{
    Time.time+=.2f;
    Check(d.Select(e) && d.MoveForPost(e) && b.Route==null, "bounded blocked probes");
}
Check(b.Queries==12 && d.PostUnreachable(e) && !d.Select(e), "exhaust the unreachable sightline once");
b.Allowed=false;
Check(!d.PostUnreachable(e), "do not defer when tactics are disabled");
b.Allowed=true;
e.TimeLastSeen+=1;
Check(!d.PostUnreachable(e) && d.Select(e), "new personal evidence resets a failed post");
Physics.Blocked=false;
Check(d.MoveForPost(e) && b.Route != null, "start moving");
Time.time+=2.1f;
var stalled=b.Route;
Check(d.MoveForPost(e) && b.Route!=stalled, "do not trust a stale moving flag");
var replacement=b.Route=new();
d.StopPostRoute();
Check(b.Route==replacement, "never cancel a replacement route");

// The current corner is checked even when the path predates the sighting.
e = new Enemy { Seen = false };
b = new Scene { Position = new(0,0,35) };
d = new EnemyDecisionClass { Bot=b };
Vector3 under = new(0,0,0);
bool Block(params Vector3[] corners) => d.RefusePostApproach(e, corners);
Check(!Block(under), "allow an old route before a personal sighting");
e.Seen = true;
e.IsScavMarksman = false;
Check(!Block(under), "other roles are not posts");
e.IsScavMarksman = true;
b.IsPMC = false;
Check(!Block(under), "other bots use ordinary paths");
b.IsPMC = true;
e.EnemyKnown = false;
Check(!Block(under), "forgotten contact cannot block a path");
e.EnemyKnown = true;
b.Allowed = false;
Check(!Block(under), "honor disabled tactics");
b.Allowed = true;
b.Using = true;
Check(!Block(under), "do not obstruct urgent medical movement");
b.Using = false;
b.ProtectEntryPath = true;
Check(!Block(under), "protect ongoing door transit");
b.ProtectEntryPath = false;
b.CurrentCombatDecision = ECombatDecision.AvoidGrenade;
Check(!Block(under), "allow emergency escape");
b.CurrentCombatDecision = ECombatDecision.Search;
b.CurrentSquadDecision = ESquadDecision.BoundingRetreat;
Check(!Block(under), "allow squad withdrawal");
b.CurrentSquadDecision = ESquadDecision.None;
Check(!Block(new Vector3(30,0,30), new Vector3(30,0,-30)), "safe path around a post");
Check(!Block(new Vector3(0,0,20)), "exactly on the perimeter");
Check(!Block(new Vector3(0,10,25), new Vector3(0,10,0)), "stairs clear the low region before entering");
Check(!d.Select(e) && b.Queries == 0, "no probe on safe paths or just from proximity outside");
b.Position = new(0,0,212);
Check(!Block(new Vector3(0,0,20.28f), new Vector3(0,0,19.6f)), "Streets: take the safe approach to the post");
Check(!Block(under) && !d.Select(e) && b.Queries == 0, "a distant corner cannot exhaust local detours");
b.Position = new(0,0,35);
Check(Block(under), "reject the current destination after spotting the post");
Check(Block(new Vector3(0,0,-26)), "reject a crossing even with a safe endpoint");
Check(Block(new Vector3(25,0,25), new Vector3(-25,0,-25)), "inspect segments beyond the first corner");
Check(Block(new Vector3(0,10,0)), "a climb that stays low too long is unsafe");
Check(!Block(new Vector3(0,18,0)), "a sufficiently steep climb clears the base");
Check(b.Queries == 0, "the route check needs no new NavMesh query");
b.CurrentSquadDecision = ESquadDecision.PushSuppressedEnemy;
Check(d.NeedsPostDetour(e, b.CurrentSquadDecision) && d.Select(e), "request a detour from outside during a squad push");
Check(!d.NeedsPostDetour(e, ESquadDecision.Retreat), "do not override defensive orders");
Check(!d.NeedsPostDetour(new Enemy { EnemyProfileId = "other" }, ESquadDecision.GroupSearch), "contact-specific detour");
b.CurrentSquadDecision = ESquadDecision.None;
b.Shortcut = true;
Check(d.MoveForPost(e) && b.Route == null, "reject a detour crossing underneath");
b.Shortcut = false;
Time.time += .2f;
Check(d.Select(e) && d.MoveForPost(e) && b.Route != null, "start a lateral detour after a blocked probe");
var stop = b.Route.corners[^1];
Check(stop.z >= 20 && stop.z < 35 && stop.x != 0 && !Block(stop), "detour stays on the near side");
b.Position = new(0,0,8);
Check(!Block(new Vector3(0,0,28)) && !Block(new Vector3(25,0,8)), "allow escape from inside");
Check(Block(new Vector3(0,0,-30)), "no crossing the center while escaping");
b.Position = new(0,0,0);
Check(!Block(new Vector3(8,0,0)), "directly below can still move out");
b.Position = new(0,11,30);
Check(!Block(new Vector3(0,11,0)), "same floor is not underneath");
Check(Block(new Vector3(0,0,0)), "do not descend underneath a known post");
b.Position = new(0,0,35);
e.Position = new(0,3.99f,0);
Check(!Block(under) && !d.Select(e), "discard stale post when elevation changes");
e.Position = new(0,4,0);
e.IsVisible = e.CanShoot = true;
Check(Block(under) && !d.Select(e), "keep a visible contact without running beneath it");
e.IsVisible = e.CanShoot = false;
d = new EnemyDecisionClass { Bot=b=new Scene { Position=new(0,0,35) } };
Physics.Blocked = true;
for (int i=0; i<13; i++)
{
    Time.time += .2f;
    Check(Block(under) && d.Select(e) && d.MoveForPost(e), "repeated approaches share one detour budget");
}
Check(b.Queries == 12 && d.PostUnreachable(e) && Block(under) && !d.Select(e), "do not retry forever");

// Customs: two PMCs used SMGs against a rooftop sniper. One closed to 41 m.
var muzzle = new Vector3(12,1.3f,-47);
float[] ranges = [40.6f, 71.4f, 224.9f, 225.7f, 226.5f, 230.9f, 233.7f, 231.6f, 234f, 223.3f, 225.3f, 254.5f, 256.6f, 259.3f];
foreach (float range in ranges)
{
    var target = muzzle + new Vector3(MathF.Sqrt(range*range - 400f),20,0);
    foreach (float speed in new[] { 315f, 385f, 880f })
    {
        Check(ContactAimPoint.Calculate(muzzle, target, default, speed, true) == target, "do not lift a stationary marksman opening");
        var motion = new Vector3(0,0,2);
        var lead = ContactAimPoint.Calculate(muzzle, target, motion, speed, true);
        Check((lead - target - motion*(range/speed)).magnitude < 0.0001f, "retain lead without extra rise");
        var normal = ContactAimPoint.Calculate(muzzle, target, motion, speed, false);
        Check(normal == target + PlayerMovementController.Util.CalculateBallisticOffset(muzzle, target, motion, speed),
            "unchanged native solution for other contacts, including an alerted sniper");
    }
}
foreach (float speed in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
    Check(ContactAimPoint.Calculate(muzzle, e.Position, Vector3.forward, speed, true) == e.Position, "unknown muzzle speed");

Console.WriteLine($"{checks} marksman aim, route and interrupt checks passed.");
