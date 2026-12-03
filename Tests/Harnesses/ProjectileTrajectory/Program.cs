using EFT.Interactive;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.Classes.WeaponFunction;
using UnityEngine;

int checks=0;
void Expect(bool condition,string name) {checks++; if(!condition) throw new Exception(name);}
var budget=new ProjectileFrameBudget();
Expect(budget.TryBegin(0)&&budget.TryBegin(0)&&!budget.TryBegin(0),"two global slots per frame");
Expect(budget.TryBegin(1),"frame resets slots");
budget.Charge(System.Diagnostics.Stopwatch.Frequency);
Expect(!budget.TryBegin(1),"time budget");
var test=new GrenadeThrowDecider();
var places=test.Bot.GoalEnemy.KnownPlaces;
places.LastKnownPlace = places.LastSeenPlace = new EnemyPlace();
var phases=new List<string>();
test.OnTacticalThrow += (id,phase)=>phases.Add(phase);
bool RunTo(string result)
{
    phases.Clear();
    for (int i=0;i<32 && !phases.Contains(result);i++) test.Tick();
    return phases.Contains(result);
}
Expect(RunTo("prepared") && test.Throws==0, "preparation before execution");
var native=test.BotOwner.Grenades.AIGreanageThrowData;
test.Bot.Transform.WeaponRoot=new(1,2,3);
Expect(test.Tick() && test.Throws==1,"native accepted execution");
var actual=AIGrenadeHelper.Calls[^1];
Expect(actual.Target.x==native.Target.x && actual.Ang==native.Ang && actual.Position.x==1,"same fixed aim, new hand origin");
Expect(RunTo("prepared"),"prepare expiration case");
int oldCalls=AIGrenadeHelper.Calls.Count;
test.BotOwner.Grenades.ReadyToThrow=false;
Expect(!test.Tick() && AIGrenadeHelper.Calls.Count==oldCalls,"idle hands do not spend a native arc query");
test.BotOwner.Grenades.ReadyToThrow=true;
Time.time+=.51f;
Expect(RunTo("native-preparation-expired") && test.Throws==1 && AIGrenadeHelper.Calls.Count==oldCalls,
    "expired prepared solution cannot be renewed in the execution frame");
Expect(RunTo("prepared"),"prepare repeat");
AIGrenadeHelper.Accept=_=>false;
Expect(RunTo("native-revalidation-failed") && test.Throws==1,"obstructed before release");
Expect(RunTo("no-native-arc") && test.Throws==1,"all native solutions blocked");
AIGrenadeHelper.Accept=_=>true;
places.LastSeenPlace=null;
Expect(RunTo("insufficient-contact"),"secondhand position");
places.LastHeardPlace=places.LastKnownPlace;
test.Bot.GoalEnemy.TimeSinceLastKnownUpdated=21;
Expect(RunTo("insufficient-contact"),"expired evidence");
test.Bot.GoalEnemy.TimeSinceLastKnownUpdated=1;
test.FriendlyClear=false;
Expect(RunTo("friendly-near-target"),"teammate near target");
test.FriendlyClear=true;
test.Bot.DoorTactic.Result=new Door();
AIGrenadeHelper.Accept=point=>point.x<15;
Expect(RunTo("prepared") && test.BotOwner.Grenades.AIGreanageThrowData.Target.x<15,"open door alternative");
test.Bot.DoorTactic.Result.DoorState=EDoorState.Shut;
Expect(RunTo("target-changed") && test.Throws==1,"door closed before release");
test.Bot.DoorTactic.Result=null;
test.Bot.GoalEnemy.VisiblePathPoint=new(17,0,0);
AIGrenadeHelper.Accept=point=>point.x==17;
Expect(RunTo("thrown") && test.Throws==2,"blind corner fallback");
phases.Clear();
test.Tick();
int startedCalls=AIGrenadeHelper.Calls.Count;
test.ContinueTacticalThrow();
Expect(AIGrenadeHelper.Calls.Count==startedCalls,"one planner step per bot per frame");
for(int i=0;i<12;i++)
{
    ++Time.frameCount; Time.time+=.02f; test.ContinueTacticalThrow();
}
Expect(phases.Contains("prepared") && test.Throws==2,"regular bot updates prepare the path without throwing");
test.Bot.LocalOwner=false;
test.ContinueTacticalThrow();
test.Bot.LocalOwner=true;
phases.Clear();
for(int i=0;i<3;i++){ ++Time.frameCount; Time.time+=.02f; test.ContinueTacticalThrow(); }
Expect(phases.Count==0 && test.Throws==2,"old preparations cannot resume after authority loss");
Console.WriteLine($"{checks} trajectory preparation and execution checks passed");
