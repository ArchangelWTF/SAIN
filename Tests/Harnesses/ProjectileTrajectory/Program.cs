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
test.AllowRelease=false;
int beforeRetry=AIGrenadeHelper.Calls.Count;
Expect(!test.Tick() && test.Throws==0 && !phases.Contains("thrown"), "native release refused");
Expect(test.BotOwner.Grenades.SquadNotifications==1,"unchanged native solution not announced twice");
test.AllowRelease=true;
test.Bot.Transform.WeaponRoot=new(1,2,3);
Expect(test.Tick() && test.Throws==1 && test.BotOwner.Grenades.SquadNotifications==2,"changed hand origin updates native arc before release");
Expect(AIGrenadeHelper.Calls.Count==beforeRetry+2 && phases.Count(p=>p=="prepared")==1 &&
    phases.Count(p=>p=="thrown")==1, "retry rechecks the same arc once without a new search or preparation event");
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
var inventory = new GrenadeThrowDecider();
var pack = inventory.Player.Inventory.Slots;
var shortTimer = new EFT.InventoryLogic.ThrowWeap {GetExplDelay=2.5f};
var spare = new EFT.InventoryLogic.ThrowWeap {GetExplDelay=2.5f};
var longTimer = new EFT.InventoryLogic.ThrowWeap {GetExplDelay=5f};
var controller = new EFT.BotGrenadeController();
Expect(!inventory.TestInventory(controller) && inventory.PreferredTimedGrenade(35,true)==null,"empty inventory");
pack.Add(new EFT.InventoryLogic.ThrowWeap {IsDummy=true});
pack.Add(new EFT.InventoryLogic.ThrowWeap {ThrowType=EFT.InventoryLogic.ThrowWeapType.smoke_grenade});
Expect(!inventory.TestInventory(controller),"unusable resources refuse the throw");
pack.Add(new EFT.InventoryLogic.ThrowWeap {GetExplDelay=float.NaN});
pack.Add(new EFT.InventoryLogic.ThrowWeap {MinTimeToContactExplode=0});
Expect(inventory.PreferredTimedGrenade(10,true)==null,"invalid timer and impact item excluded");
pack.AddRange(new[] {longTimer,shortTimer,spare});
Expect(inventory.PreferredTimedGrenade(35,true)==shortTimer,"indoor timer and stable tie");
Expect(inventory.PreferredTimedGrenade(19.99f,false)==shortTimer && inventory.PreferredTimedGrenade(20,false)==longTimer,"outdoor distance boundary");
var contact = inventory.Bot.GoalEnemy;
contact.KnownPlaces.LastKnownPlace = contact.KnownPlaces.LastHeardPlace = new EnemyPlace();
var arc = new AIGreanageThrowData { Target=new(35,0,0) };
controller.AIGreanageThrowData=arc;
controller.grenade=longTimer;
inventory.Player.Environment=EnvironmentType.Indoor;
Expect(inventory.TestSelection(controller,arc) && controller.grenade==shortTimer,"native indoor environment applies the choice");
inventory.Player.Environment=EnvironmentType.Outdoor;
arc.Target=new(25,0,0);
Expect(inventory.TestSelection(controller,arc) && controller.grenade==longTimer,
    "re-evaluated outdoor arc now prefers the long fuse");
arc.Target=new(15,0,0);
Expect(inventory.TestSelection(controller,arc) && controller.grenade==shortTimer,
    "the shorter accepted arc selects the first short fuse in inventory");
pack.Clear();
Expect(inventory.TestSelection(controller,arc) && controller.grenade==shortTimer &&
    ReferenceEquals(controller.AIGreanageThrowData,arc) && !arc.ThrowComplete,
    "no substitute preserves the exact native item and its accepted arc");
pack.Add(longTimer);
inventory.Player.Environment=EnvironmentType.Outdoor;
Expect(inventory.TestSelection(controller,arc) && controller.grenade==longTimer,"single legal inventory item selected");
Time.time=100;
UnityEngine.Random.value=.6f;
Expect(!inventory.TestJudgment(),"fresh personal contact, base 50");
UnityEngine.Random.value=.1f;
Time.time+=1;
Expect(!inventory.TestJudgment(),"same opportunity retains its roll");
Time.time+=3;
Expect(inventory.TestJudgment(),"new opportunity can pass");
Time.time+=4;
UnityEngine.Random.value=.65f;
Expect(inventory.TestJudgment(),"stable personal position raises chance");
contact.TimeSinceLastKnownUpdated=15;
Expect(!inventory.TestJudgment(),"older contact lowers chance");
contact.TimeSinceLastKnownUpdated=float.NaN;
Expect(!inventory.TestJudgment(),"nonfinite age rejected");
contact.TimeSinceLastKnownUpdated=0;
contact.KnownPlaces.LastHeardPlace=null;
Expect(!inventory.TestJudgment(),"shared-only position rejected");

// Make a new opportunity for each roll, leaving room, vulnerability and camping bonuses inactive.
foreach (float age in new[] { 10f, 10.01f, 20f, 20.01f })
{
    float chance = age <= 10f ? 50f : age <= 20f ? 30f : 0f;
    foreach (float roll in new[] { .29f, .31f, .49f, .51f })
    {
        var probe = new GrenadeThrowDecider();
        var foe = probe.Bot.GoalEnemy;
        foe.KnownPlaces.LastKnownPlace = foe.KnownPlaces.LastHeardPlace = new EnemyPlace();
        foe.TimeSinceLastKnownUpdated = age;
        UnityEngine.Random.value = roll;
        Expect(probe.TestJudgment() == (roll * 100f < chance), $"judgment at {age} s with roll {roll}");
    }
}

AIGrenadeHelper.Accept = _ => true;
foreach (float age in new[] { 10f, 10.01f, 20f, 20.01f })
foreach (float distance in new[] { 44.99f, 45f, 45.01f })
{
    var probe = new GrenadeThrowDecider();
    var foe = probe.Bot.GoalEnemy;
    foe.KnownPlaces.LastKnownPlace = foe.KnownPlaces.LastHeardPlace = new EnemyPlace { Position = new(distance, 0, 0) };
    foe.TimeSinceLastKnownUpdated = age;
    int callsBefore = AIGrenadeHelper.Calls.Count;
    for (int frame = 0; frame < 24 && probe.Throws == 0; frame++)
        probe.Tick();
    bool eligible = distance <= 45f && age <= 20f;
    Expect((probe.Throws == 1) == eligible, $"release at {distance} m after {age} s");
    Expect((AIGrenadeHelper.Calls.Count > callsBefore) == eligible, $"native arc query at {distance} m after {age} s");
}
foreach (bool judgment in new[]{ false, true })
foreach (float range in new[]{30f,45f})
foreach (float delta in new[]{-.01f,0f,.01f})
foreach (float age in new[]{10f,20f,20.01f})
{
    var probe=new GrenadeThrowDecider();
    GrenadeThrowDecider.GlobalSettings.General.JudgeOffensiveGrenades=judgment;
    GrenadeThrowDecider.GlobalSettings.General.TacticalThrowRange=range;
    var contactPlace=new EnemyPlace { Position=new(range+delta,0,0) };
    probe.Bot.GoalEnemy.KnownPlaces.LastKnownPlace=probe.Bot.GoalEnemy.KnownPlaces.LastHeardPlace=contactPlace;
    probe.Bot.GoalEnemy.TimeSinceLastKnownUpdated=age;
    int before=AIGrenadeHelper.Calls.Count;
    bool expected=!judgment || delta<=0 && age<=20;
    Expect(probe.TestNativeTarget()==expected && (AIGrenadeHelper.Calls.Count>before)==expected,
        $"native FindThrowTarget range={range}+{delta}, age={age}, judgment={judgment}");
}
Console.WriteLine($"{checks} trajectory, judgment and inventory checks passed");
