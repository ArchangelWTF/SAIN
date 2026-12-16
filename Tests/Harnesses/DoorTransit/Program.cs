using System.Diagnostics;
using EFT;
using EFT.Interactive;
using SAIN.SAINComponent.Classes.Mover;
using SAIN.Models.Enums;
using UnityEngine;
using RoutePoint = System.Numerics.Vector3;

int passed = 0;
void Expect(bool ok, string description)
{
    if (!ok) throw new InvalidOperationException(description);
    passed++;
}

bool valid = Doorway.TryCreate(new(-1,0,0), new(1,0,0), 0, out var frame);
Expect(valid, "decode fixed doorway span");
Expect(!Doorway.TryCreate(new(-1,0,0), new(1,.7f,0), 0, out _), "reject sloped frame");
Expect(!Doorway.TryCreate(new(-1,0,0), new(1,0,0), float.NaN, out _), "reject missing height");
Expect(!Doorway.TryCreate(new(0,0,0), new(.15f,0,0), 0, out _), "reject degenerate opening");
float Distance(params RoutePoint[] route) => frame.RouteDistance(route, 3f);
Expect(Distance(new(0,0,-1), new(0,0,1)) == 1f, "actual route crosses the frame");
Expect(Distance(new(0,0,-2), new(0,0,-1), new(0,0,2)) == 2f, "route distance across corners");
Expect(float.IsPositiveInfinity(Distance(new(0,0,-2),new(4,0,-1),new(0,0,2))), "too long around a corner");
Expect(float.IsPositiveInfinity(Distance(new(2,0,-1),new(2,0,2))), "ignore nearby door off path");
Expect(float.IsPositiveInfinity(Distance(new(0,3,-1),new(0,3,1))), "ignore another floor");
Expect(!frame.Crossed(new(0,0,.1f),1) && frame.Crossed(new(0,0,.4f),1), "prove crossing beyond threshold");
Expect(!frame.Crossed(new(3,0,.4f),1) && !frame.Crossed(new(0,3,.4f),1), "reject crossing beside or above opening");
var approach = new RoutePoint[]{new(5,0,-3),new(5,0,3)};
bool Watch(RoutePoint target,out RoutePoint point) =>
    SAIN.SAINComponent.Classes.Tactics.SquadEntrance.TryWatchPoint(frame,approach,target,out point);
Expect(Watch(new(1,0,3),out var watch) && watch.Z == -2.5f,"select the outside of an alternate opening");
Expect(Watch(new(1,0,-3),out watch) && watch.Z == 2.5f,"swap the watch side when the contact changes sides");
Expect(!Watch(new(0,0,0),out _) && !Watch(new(0,0,float.NaN),out _),"refuse ambiguous contact side");
Expect(!Watch(new(0,2,2),out _) && !Watch(new(0,0,13),out _),"skip another floor or a distant opening");
Expect(!SAIN.SAINComponent.Classes.Tactics.SquadEntrance.TryWatchPoint(frame,new RoutePoint[]{new(0,0,-2),new(0,0,3)},new(0,0,2),out _),
    "the door used by the first participant cannot be the alternate entrance");

var budget = new DoorTransitBudget();
Expect(budget.TryBegin(1 / 60d,1) && budget.TryBegin(1 / 60d,2) && !budget.TryBegin(1 / 60d,3), "two probes per frame");
Expect(!budget.TryBegin(2 / 60d,1) && budget.TryBegin(2 / 60d,3) && budget.TryBegin(2 / 60d,1), "queued actor first");
budget.Charge(Stopwatch.Frequency);
Expect(!budget.TryBegin(2 / 60d,4) && !budget.TryBegin(3 / 60d,5) && budget.TryBegin(7 / 60d,5), "cost bound and abandoned requests expire");

foreach (int fps in new[] { 30, 40, 60, 120, 144, 240 })
{
    var shared = new DoorTransitBudget();
    int accepted = 0;
    for (int tick = 0; tick <= fps; tick++)
        while (shared.TryBegin(tick / (double)fps, 1)) accepted++;
    Expect(accepted == 122, $"120 probes per second plus two initial probes at {fps} FPS");
    int afterStall = 0;
    while (shared.TryBegin(30d, 1)) afterStall++;
    Expect(afterStall == 4, "bounded catch-up after a stall");
    shared.Charge(Stopwatch.Frequency);
    Expect(!shared.TryBegin(30.001d, 1), "faster render frames do not reset the CPU allowance");
}

var orphan = new DoorOpener();
orphan.BotOwner.Interacting = true;
orphan.ReconcileNativeInteraction(0);
orphan.Animating = true;
orphan.ReconcileNativeInteraction(4);
orphan.Animating = false;
orphan.ReconcileNativeInteraction(6);
orphan.ReconcileNativeInteraction(8.99f);
Expect(orphan.BotOwner.Updates == 0, "Door animation resets the orphan timer");
orphan.ReconcileNativeInteraction(9);
orphan.ReconcileNativeInteraction(13);
Expect(orphan.BotOwner.Updates == 1, "Only a persistent orphan requests native interaction expiry");
var runtime = new DoorOpener();
var path = new BotPathDataManual { PathCorners = [new(new(0,0,2))] };
path.Bot = runtime.Bot;
runtime.Bot.DoorOpener = runtime;
runtime.Bot.ActivePath = path;
var side = Link("side", 4f, 0f);
var door = Link("office", 0f, 0f);
var voxel = runtime.BotOwner.CurVoxel;
voxel.DoorLinks = [side,door];
runtime.Candidates.AddRange(voxel.DoorLinks.Select(link=>new DoorDataStruct(link)));
var calls = new List<(string door, string reason)>();
runtime.OnDoorTransit += (_,_,_) => throw new InvalidOperationException("external observer");
runtime.OnDoorTransit += (id,reason,_) => calls.Add((id,reason));
runtime.Bot.Position = new(0,0,-2);
Time.time = 10f;
bool Tick()
{
    Time.time += .125f;
    Time.frameCount++;
    return runtime.UpdateTransit(path, Time.time);
}
Expect(!Tick() && runtime.TransitStopsSprint(path) && runtime.TransitSpeedLimit()==1f, "approach stops sprint without a speed cap");
path.RequestStartSprint(ESprintUrgency.High,"escape");
Expect(!path.Running && !path.WantToSprint && path.SprintReason == "escape", "suppressed sprint is visibly a walk to every consumer");
runtime.Bot.Position = new(0,0,-1);
Tick();
Expect(runtime.TransitSpeedLimit()==.25f && calls.Contains(("office","slowing")), "slow on obstructed route with observed door identity");
var data = runtime.Candidates[0];
var type = EInteractionType.Open;
int index = 0;
Expect(!runtime.Select(true,ref type,ref data,ref index), "ignore native ray to sideways door");
Expect(!runtime.Select(false,ref type,ref data,ref index), "no retry while still moving");
for (int i=0;i<8;i++) Tick();
var second = runtime.Candidates[1];
second.LastOpenTime = Time.time;
runtime.Candidates[1] = second;
Expect(!runtime.Select(false,ref type,ref data,ref index), "respect native cooldown on retry");
second.LastOpenTime = 0f;
runtime.Candidates[1] = second;
Expect(runtime.Select(false,ref type,ref data,ref index) && index==1 && data.Door==door.Door && type==EInteractionType.Open,
    "retry only the actual route door with its native list index");
Expect(calls.Contains(("office","recovery")), "publish retry after admission");
var completed = data;
completed.OnInteract(EDoorState.Open);
runtime.Succeeded(completed);
data = runtime.Candidates[1];
Expect(!runtime.Select(true,ref type,ref data,ref index), "refilled voxel candidates cannot bypass a successful interaction cooldown");
Expect(!runtime.Select(false,ref type,ref data,ref index), "recovery also observes cooldown after candidate rebuild");

door.Opening = new Owner();
Tick();
Expect(runtime.SelectionSuppressed(path) && !runtime.TransitStopsSprint(path), "another actor owns the door");
door.Opening = null;
runtime.SetOwnInteraction(true);
runtime.ActiveDoor = data;
door.Door.DoorState = EDoorState.Interacting;
Tick();
Expect(runtime.TransitSpeedLimit()==.25f && !path.Running, "own close blocked animation retains speed cap independently of interaction state");
bool replannedWhileInteracting = false;
for (int i=0;i<45;i++) replannedWhileInteracting |= Tick();
Expect(!replannedWhileInteracting, "long native interaction never replans");
door.Door.DoorState = EDoorState.Open;
Tick();
Expect(runtime.TransitSpeedLimit()==1f && path.Running && path.WantToSprint, "own clear animation releases caps and prior sprint becomes effective");
runtime.SetOwnInteraction(false);
type = EInteractionType.Close;
Expect(!runtime.TransitStopsSprint(path) && runtime.TransitSpeedLimit()==1f && !runtime.Select(true,ref type,ref data,ref index),
    "clear opening leaves sprint, speed and leaf alone");
Physics.Hit = door.Door.Collider;
Tick();
path.RequestEndSprint(ESprintUrgency.None,"cover");
Expect(runtime.TransitStopsSprint(path) && runtime.TransitSpeedLimit()==.25f && runtime.Select(true,ref type,ref data,ref index),
    "an open leaf must physically block the corridor before closing");
Physics.Hit = null;
runtime.Bot.Position = new(0,0,.05f);
Tick();
Expect(!calls.Contains(("office","crossed")), "straddling the doorway does not prove a crossing");
runtime.Bot.Position = new(0,0,.45f);
Tick();
Expect(calls.Count(e=>e==("office","crossed"))==1, "record physical crossing even after route clears");
Expect(!path.Running && !path.WantToSprint && path.SprintReason == "cover", "latest stop request survives release");
path.RequestStartSprint(ESprintUrgency.High,"resume");
Expect(path.Running && path.WantToSprint, "normal sprint request outside the restriction");

runtime.Bot.Position = new(0,0,-1);
door.Door.DoorState = EDoorState.Shut;
Tick();
runtime.Bot.Position = new(0,0,.5f);
path.TimeStarted++;
Tick();
Expect(calls.Count(e=>e==("office","crossed"))==1, "new path generation cannot inherit previous crossing evidence");
runtime.Bot.Position = new(0,0,-1);
Tick();
runtime.Bot.CurrentAction = new();
runtime.Bot.Position = new(0,0,.5f);
Tick();
Expect(calls.Count(e=>e==("office","crossed"))==1, "new action cannot inherit previous crossing evidence");
runtime.Bot.Position = new(0,0,-1);
Tick();
path.PausedRequested = true;
Tick();
Expect(!runtime.TransitStopsSprint(path) && runtime.TransitSpeedLimit()==1f, "paused path releases movement");
path.PausedRequested = false;
Tick();
runtime.Bot.CurrentAction = new();
Expect(runtime.TransitSpeedLimit()==1f, "new action immediately gets original requested speed");
Tick();
Time.time += .36f;
Expect(!runtime.TransitStopsSprint(path) && runtime.TransitSpeedLimit()==1f, "observations expire without another tick");
runtime.Bot.HasAuthority = false;
Tick();
Expect(!runtime.TransitStopsSprint(path) && !runtime.SelectionSuppressed(path), "foreign authority falls back to native");
runtime.Bot.HasAuthority = true;
runtime.Bot.Eligible = false;
Tick();
Expect(!runtime.TransitStopsSprint(path), "unsupported role untouched");
runtime.Bot.Eligible = true;
runtime.Player.IsGrounded = false;
Tick();
Expect(!runtime.TransitStopsSprint(path), "airborne bot untouched");
runtime.Player.IsGrounded = true;
SAINPlugin.LoadedPreset.Doors.DoorTransitEnabled = false;
Tick();
Expect(!runtime.TransitStopsSprint(path), "disabled setting restores original path behavior");
SAINPlugin.LoadedPreset.Doors.DoorTransitEnabled = true;
Tick();
bool blocked = false;
for (int i=0;i<42 && !blocked;i++)
{
    // The path generation may churn while the actor still stands against the same physical door.
    path.TimeStarted += .25f;
    blocked = Tick();
}
Expect(blocked && calls.Contains(("office","replan")), "bounded reconsideration survives repeated path generations");
Expect(runtime.TransitSpeedLimit()==1f && !runtime.TransitStopsSprint(path), "release after cancellation");

// The door spans x from -.5 to .5 and its leaf swings towards negative z.
Expect(DoorSwing.TryCreate(new(-.5f,0,0), new(1,0,0), new(0,0,-1), out var swing), "read a hinged leaf");
Expect(!DoorSwing.TryCreate(new(0,0,0), default, new(0,0,-1), out _), "refuse a leaf without a length");
Expect(swing.Contains(new(0,0,-.6f)) && !swing.Contains(new(0,0,.6f)), "only the pull side is swept");
Expect(!swing.Contains(new(0,3,-.6f)) && !swing.Contains(new(1.5f,0,-1.3f)) && !swing.Contains(new(-1.2f,0,-.6f)), "ignore other floors and both sides of the frame");
Expect(!swing.Contains(swing.StepOut(new(0,0,-.6f))) && !swing.Contains(swing.StepOut(new(-.5f,0,0))), "stepping out always leaves the sweep");
Expect(swing.TryPassEnd(new(-1,0,-.5f), new(1,0,-.5f), out var pass, out var past) && pass.X < -.5f && past.X > -.5f && pass.Z < -1.4f,
    "pass the free end on the own side first");
Expect(!swing.TryPassEnd(new(1,0,-.5f), new(2,0,-.5f), out _, out _), "no detour while the leaf is not in between");

var world = Comfort.Common.Singleton<GameWorld>.Instance = new GameWorld();
(DoorOpener opener, BotPathDataManual route, NavMeshDoorLink pulled) Approach()
{
    Time.time += 10f;
    var link = Link("pulled", 0f, 0f);
    var opener = new DoorOpener();
    var route = new BotPathDataManual { Bot = opener.Bot, PathCorners = [new(new(0,0,2))] };
    opener.Bot.DoorOpener = opener;
    opener.Bot.ActivePath = route;
    opener.Bot.Position = new(0,0,-.8f);
    opener.BotOwner.CurVoxel = new NavGraphVoxelSimple { DoorLinks = [link] };
    world.AllAlivePlayersList.Clear();
    world.AllAlivePlayersList.Add(opener.Player);
    Physics.Hit = link.Door.Collider;
    DoorSwingSpace.Touching = null;
    return (opener, route, link);
}
bool Use(DoorOpener opener, BotPathDataManual route)
{
    Time.time += .125f;
    Time.frameCount++;
    if (opener.UpdateTransit(route, Time.time)) throw new InvalidOperationException("replanned");
    return opener.SelectDoor(out var kind, out var chosen, route) && (opener.Interacting || opener.TryInteractWithDoor(kind, Time.time, chosen));
}
{
    var (opener, route, link) = Approach();
    Expect(Use(opener, route) && opener.Interacting && opener.StepOutTarget == null, "use the door from where the bot stands");
    link.Door.DoorState = EDoorState.Interacting;
    Expect(Use(opener, route) && opener.StepOutTarget is Vector3 clear && !swing.Contains(new(clear.x,clear.y,clear.z)), "step out of the leaf's way");
    Expect(opener.TransitSpeedLimit() == 1f, "stepping out is not slowed down by the door approach");
    for (int i = 0; i < 12; i++) Use(opener, route);
    Expect(opener.Interacting, "wait for a leaf that is still swinging");
    link.Door.CurrentAngle = 90;
    Expect(!Use(opener, route) && !opener.Interacting && opener.StepOutTarget == null, "go once the leaf has stopped");
}
{
    var (opener, route, link) = Approach();
    Use(opener, route);
    link.Door.DoorState = EDoorState.Interacting;
    for (int i = 0; i < 24; i++) Use(opener, route);
    Expect(!opener.Interacting, "a leaf that never arrives does not hold the bot");
}
foreach (string owner in new[] { "entry", "tactic", "setting" })
{
    var (opener, route, link) = Approach();
    opener.HasTacticalEntry = owner == "entry";
    opener.Bot.DoorTactic.Active = owner == "tactic";
    SAINPlugin.LoadedPreset.Doors.StepClearOfDoors = owner != "setting";
    world.AllAlivePlayersList.Add(new PlayerDouble { Position = new(0,0,-.5f) });
    Expect(Use(opener, route) && !opener.WaitingForSwing, owner + " never waits for the swing");
    link.Door.DoorState = EDoorState.Interacting;
    Expect(Use(opener, route) && opener.StepOutTarget == null, owner + " keeps its own position");
    opener.SetOwnInteraction(false);
    link.Door.DoorState = EDoorState.Open;
    DoorSwingSpace.Touching = link.Door;
    opener.Bot.Position = new(-1,0,-.5f);
    route.PathCorners = [new(new(1,0,-.5f))];
    Expect(!opener.TryWalkRoundLeaf(route, Time.time), owner + " never walks round the leaf");
    SAINPlugin.LoadedPreset.Doors.StepClearOfDoors = true;
}
{
    var (opener, route, link) = Approach();
    var mate = new PlayerDouble { Position = new(0,0,-.5f) };
    world.AllAlivePlayersList.Add(mate);
    SAINPlugin.LoadedPreset.Doors.DoorTransitBlockedLimit = 2f;
    float from = Time.time;
    while (!Use(opener, route))
    {
        Expect(opener.WaitingForSwing && link.Door.DoorState == EDoorState.Shut, "hold off while a mate stands in the swing");
        Expect(Time.time - from < 4f, "the wait is bounded");
    }
    SAINPlugin.LoadedPreset.Doors.DoorTransitBlockedLimit = 4f;
    Expect(Time.time - from > 2.9f && opener.Interacting, "waiting longer than the blocked limit opens the door and never replans");
}
{
    var (opener, route, link) = Approach();
    var mate = new PlayerDouble { Position = new(0,0,-.5f) };
    world.AllAlivePlayersList.Add(mate);
    Expect(!Use(opener, route) && opener.WaitingForSwing, "wait for the mate");
    mate.Position = new(0,0,-3);
    Expect(Use(opener, route) && !opener.WaitingForSwing, "open as soon as the swing is free");
}
{
    var (opener, route, link) = Approach();
    link.Door.DoorState = EDoorState.Open;
    DoorSwingSpace.Touching = link.Door;
    opener.Bot.Position = new(-1,0,-.5f);
    route.PathCorners = [new(new(1,0,-.5f))];
    UnityEngine.AI.NavMesh.HasRoom = false;
    Expect(opener.TryWalkRoundLeaf(route, Time.time) && opener.FollowDetour(Time.time), "step aside without room past the leaf");
    Expect(DoorSwingSpace.TryGetSwing(link.Door, out var held) && opener.StepOutTarget is Vector3 aside && !held.Contains(new(aside.x,aside.y,aside.z)), "and end up clear of the leaf");
    UnityEngine.AI.NavMesh.HasRoom = true;
    Time.time += 21f;
    Expect(opener.TryWalkRoundLeaf(route, Time.time) && opener.FollowDetour(Time.time) && opener.StepOutTarget?.x < -.5f, "walk to the end of the leaf");
    opener.Bot.Position = opener.StepOutTarget.Value;
    Expect(opener.FollowDetour(Time.time) && opener.StepOutTarget?.x > -.5f, "then step across");
    opener.Bot.Position = opener.StepOutTarget.Value;
    Expect(!opener.FollowDetour(Time.time) && opener.StepOutTarget == null, "and return to the route");
    opener.Bot.Position = new(-1,0,-.5f);
    Expect(opener.TryWalkRoundLeaf(route, Time.time), "a second attempt is allowed");
    opener.Bot.CurrentAction = new();
    Expect(!opener.FollowDetour(Time.time), "a new action ends the detour");
    Expect(!opener.TryWalkRoundLeaf(route, Time.time), "attempts are bounded");
    DoorSwingSpace.Touching = Link("opposite", -2f, 0f).Door;
    DoorSwingSpace.Touching.DoorState = EDoorState.Open;
    Expect(!opener.TryWalkRoundLeaf(route, Time.time), "a second leaf at the same place does not restart the count");
    DoorSwingSpace.Touching = link.Door;
    Time.time += 2.9f;
    Expect(!opener.TryWalkRoundLeaf(route, Time.time) && !opener.Interacting, "the leaf stays open at first");
    Time.time += 2.9f;
    opener.SelectDoor(out _, out _, route);
    Expect(opener.TryWalkRoundLeaf(route, Time.time) && opener.Interacting && opener.InteractionType == EInteractionType.Close, "a trapped bot shuts the leaf");
}
Physics.Hit = null;
world.AllAlivePlayersList.Clear();

// Test both planes through the production adapter. The door pivots a quarter turn
// about the common hinge, so only one of these routes crosses the actual opening.
foreach (string name in new[] { "DoorLink_office", "DoorLink_Custom_office" })
{
    var hinged = Link(name,0f,0f);
    hinged.name = name;
    runtime.BotOwner.CurVoxel = new NavGraphVoxelSimple { DoorLinks = [hinged] };
    runtime.Bot.Position = new(-1.7f,0f,1.3f);
    path.PathCorners = [new(new(.5f,0f,1.3f))];
    Tick();
    Expect(!runtime.TransitStopsSprint(path), name + " ignores the swung-leaf plane when the leaf is shut");
    runtime.Bot.Position = new(.35f,0f,-1f);
    path.PathCorners = [new(new(.35f,0f,1f))];
    Tick();
    Expect(runtime.TransitStopsSprint(path) && calls.Contains((name,"slowing")), name + " detects the opening away from the swing plane");
    var native = new DoorDataStruct(hinged);
    var atRange = new Vector3(.3f,0f,-2.8f);
    native.ManualUpdate(atRange, useTransitRange: true);
    Expect(native.InRangeToInteract(hinged.Door), name + " measures opening range to the closed leaf");
    native.ManualUpdate(atRange);
    Expect(!native.InRangeToInteract(hinged.Door), name + " preserves existing SAIN range outside transit");
    hinged.Door.DoorState = EDoorState.Open;
    native.ManualUpdate(atRange, useTransitRange: true);
    Expect(!native.InRangeToInteract(hinged.Door), name + " measures closure range to the swung leaf");
}

// Waypoints custom links can have a zero bottom on upper levels.
var custom = Link("waypoints",0f,3f);
custom.name="DoorLink_Custom_test";
custom.BottomY = 0;
runtime.BotOwner.CurVoxel = new NavGraphVoxelSimple { DoorLinks = [custom] };
runtime.Bot.Position = new(0,3,-1);
path.PathCorners = [new(new(0,3,2))];
Tick();
Expect(calls.Contains(("waypoints","slowing")), "custom frame endpoints and upper floor recovered");
runtime.Bot.Position = new(0,0,-1);
path.PathCorners = [new(new(0,0,2))];
Tick();
Expect(!runtime.TransitStopsSprint(path), "never project upper door onto bot's own floor");

var upper = Link("native-upper",0f,9f);
upper.BottomY = 0;
upper.Door.CollisionColliders = [new Collider { bounds = new Bounds { min = new(0,8,0) } }];
runtime.BotOwner.CurVoxel = new NavGraphVoxelSimple { DoorLinks = [upper] };
runtime.Bot.Position = new(0,8,-1);
path.PathCorners = [new(new(0,8,2))];
Tick();
Expect(calls.Contains(("native-upper","slowing")), "native upper link recovers its floor from its own physical leaf");
runtime.Bot.Position = new(0,0,-1);
path.PathCorners = [new(new(0,0,2))];
Tick();
Expect(!runtime.TransitStopsSprint(path), "bad native BottomY cannot project a measured upper door downstairs");
upper.Door.CollisionColliders[0].enabled = false;
runtime.BotOwner.CurVoxel = new NavGraphVoxelSimple { DoorLinks = [upper] };
Tick();
Expect(!runtime.TransitStopsSprint(path), "disabled collider cannot salvage an out-of-range native floor");

foreach (string name in new[] { "DoorLink_malformed", "DoorLink_Custom_malformed" })
{
    var malformed = Link(name,0f,0f);
    malformed.name = name;
    malformed.Open2 = malformed.Open1;
    runtime.BotOwner.CurVoxel = new NavGraphVoxelSimple { DoorLinks = [malformed] };
    runtime.Bot.Position = new(-1.7f,0,1.3f);
    path.PathCorners = [new(new(.5f,0,1.3f))];
    Tick();
    Expect(!runtime.TransitStopsSprint(path), name + " cannot substitute the swing plane for a degenerate opening");
}

// SelectDoor runs the real native scan, physics hit matching, C01 filter and slot assignment.
// Physics supplies only the collider that was actually hit (or a miss).
var fallback = new DoorOpener();
var fallbackPath = new BotPathDataManual { Bot = fallback.Bot, PathCorners = [new(new(0,0,1.5f))] };
fallback.Bot.ActivePath = fallbackPath;
fallback.Bot.Position = new(0,0,-.7f);
var unreadable = Link("unreadable",0f,0f);
unreadable.Open2 = unreadable.Open1;
var offRoute = Link("off-route",1.8f,0f);
var onRoute = Link("on-route",0f,0f);
var fallbackEvents = new List<string>();
fallback.OnDoorTransit += (id,_,_) => fallbackEvents.Add(id);

void Scan(params NavMeshDoorLink[] links)
{
    fallback.BotOwner.CurVoxel = new NavGraphVoxelSimple { DoorLinks = [..links] };
    Time.time += .55f;
    Time.frameCount++;
    fallback.UpdateTransit(fallbackPath,Time.time);
}
bool NativeHit(NavMeshDoorLink hit)
{
    Physics.Hit = hit?.Door.Collider;
    bool selected = fallback.SelectDoor(out var interaction,out var candidate,fallbackPath);
    if (selected) Expect(hit != null && candidate.Door == hit.Door && interaction == EInteractionType.Open,
        "native selection preserves the physically hit door, list slot and interaction");
    return selected;
}
Scan(unreadable);
Expect(!NativeHit(null), "unreadable link alone cannot synthesize an interaction");
Expect(NativeHit(unreadable), "native ray can open the unreadable door");
Scan(unreadable,offRoute);
Expect(!NativeHit(offRoute) && NativeHit(unreadable), "unknown door does not admit a valid off-route door in the same voxel");
Scan(unreadable,onRoute);
Expect(NativeHit(unreadable) && NativeHit(onRoute), "unreadable physical blocker and real route door can be selected independently");
unreadable.Opening = new Owner();
Expect(!NativeHit(unreadable), "a foreign door owner still blocks the native fallback");
unreadable.Opening = null;
unreadable.Door.NoInteractionsAllowed = true;
Expect(!NativeHit(unreadable), "a door that forbids interactions cannot be opened via fallback");
unreadable.Door.NoInteractionsAllowed = false;
unreadable.CanUse = false;
Expect(!NativeHit(unreadable), "native link refusal applies after the ray hits an unreadable door");
unreadable.CanUse = true;
Expect(!fallbackEvents.Contains(unreadable.Door.Id), "fallback cannot contribute C01 evidence for an unreadable link");
var unknownSlot = new DoorDataStruct(unreadable);
unknownSlot.OnInteract(EDoorState.Open);
fallback.Succeeded(unknownSlot);
Scan(unreadable,offRoute);
Expect(!NativeHit(unreadable), "actor cooldown survives rebuilding the unreadable link candidate");
Time.time += 5.1f;
Scan(unreadable,offRoute);
Expect(NativeHit(unreadable), "native fallback reopens after its normal cooldown");
var duplicate = Link("invalid-duplicate",0f,0f);
duplicate.Open2 = duplicate.Open1;
duplicate.Door = offRoute.Door;
Scan(duplicate,offRoute);
Expect(!NativeHit(duplicate), "invalid duplicate link cannot bypass a measured off-route door frame");
Scan(offRoute);
Expect(!NativeHit(offRoute), "ordinary off-route door remains excluded with no malformed links");
offRoute.Door.DoorState = EDoorState.Open;
Physics.Hit = offRoute.Door.Collider;
Scan(offRoute);
Expect(!fallback.SelectDoor(out _,out _,fallbackPath), "closing is opt-in even for a blocking panel");
SAINPlugin.LoadedPreset.Doors.CloseBlockingDoors = true;
Expect(fallback.SelectDoor(out var closeLeaf,out var leafData,fallbackPath)
    && closeLeaf == EInteractionType.Close && leafData.Door == offRoute.Door,
    "the open leaf can block a corridor that never crosses its frame");
offRoute.Opening = new Owner();
Expect(!fallback.SelectDoor(out _,out _,fallbackPath), "another door owner prevents the maintenance close");
offRoute.Opening = null;
Physics.Hit = null;
Expect(!fallback.SelectDoor(out _,out _,fallbackPath), "no physical blocker cannot synthesize a close");
offRoute.Door.DoorState = EDoorState.Shut;
Expect(!NativeHit(offRoute), "maintenance never opens an off-route door");
SAINPlugin.LoadedPreset.Doors.CloseBlockingDoors = false;
SAINPlugin.LoadedPreset.Doors.DoorTransitEnabled = false;
Scan(offRoute);
Expect(NativeHit(offRoute), "without C01 original SAIN can choose its raycast hit");
LayersMaskController.DoorLayer = 17;
Physics.RequiredMask = 1 << LayersMaskController.DoorLayer;
Physics.Hit = new Collider { ParentComponent=offRoute.Door };
Expect(fallback.SelectDoor(out var childAction,out var childDoor,fallbackPath)
    && childDoor.Door==offRoute.Door && childAction==EInteractionType.Open,
    "native door-only layer finds a moving child leaf when the primary collider misses");
Physics.Hit = new Collider { ParentComponent=unreadable.Door };
Expect(!fallback.SelectDoor(out _,out _,fallbackPath),
    "a nearby child leaf cannot select a different eligible door");
Physics.RequiredMask = null;
SAINPlugin.LoadedPreset.Doors.DoorTransitEnabled = true;
Physics.Hit = null;
Console.WriteLine($"Door transit: {passed} checks passed");

static NavMeshDoorLink Link(string id, float x, float y) => new()
{
    Open1 = new(x-1,y,0), Open2 = new(x+1,y,0), Close1 = new(x-1,y,0), Close2_Normal = new(x-1,y,2), BottomY = y,
    Door = new Door { Id = id, DoorState = EDoorState.Shut },
};
