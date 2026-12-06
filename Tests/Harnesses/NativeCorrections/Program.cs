using System.Numerics;
using SAIN.SAINComponent.Classes.Mover;

int checks = 0;
void Require(bool condition, string name)
{
    if (!condition) throw new Exception(name);
    checks++;
}

checks += VisionPath.Check();
LightProbe.Check(Require);
EnemyProbe.Verify(Require);
SurgeryProbe.Verify(Require);
HearingGate.Verify(Require);
VoiceReload.Verify(Require);
LeanOwner.Verify(Require);
EnemyProjectile.Verify(Require);
FeedGate.Verify(Require);
EquipmentProbe.Verify(Require);
DoorRecoveryScene.Verify(Require);
SceneSegments.VerifyNested(Require);
var paths = new Paths();
Require(SceneSegments.Sample(1)==(3,3) && SceneSegments.Queries.Count==1,"shared first hit");
Require(SceneSegments.Sample(2)==(12,9),"obstruction in the forward half affects only ported actors");
Require(SceneSegments.Queries[1]==(Vector3.UnitX*6,Vector3.UnitX*6),"forward query reaches the endpoint");
Require(SceneSegments.Sample(3)==(3,12),"original backwards query remains available to other consumers");
Require(SceneSegments.Sample(0)==(12,12),"unobstructed endpoints agree");
paths.Enemy.KnownPlaces.LastKnownPosition = Vector3.UnitX;
Require(paths.ShallCalcNewPath(2), "first path");
paths.Enemy.KnownPlaces.LastKnownPosition = Vector3.UnitY;
Require(!paths.ShallCalcNewPath(2.1f), "respect path throttle");
Require(paths.ShallCalcNewPath(4), "process the stationary target after the throttle expires");
Require(!paths.ShallCalcNewPath(6), "skip unchanged points");
paths.Bot.Position = new Vector3(3, 0, 0);
Require(paths.ShallCalcNewPath(6), "observer movement");
paths.Clear();
Require(paths.ShallCalcNewPath(8), "clear invalidates both ends of a cached path");
paths.Enemy.EnemyKnown = false;
Require(!paths.ShallCalcNewPath(10), "no path to unknown enemy");
paths.Enemy.EnemyKnown = true;
paths.Enemy.KnownPlaces.LastKnownPosition = null;
Require(!paths.ShallCalcNewPath(10), "missing location");
paths.Bot.Owned = false;
paths.Enemy.KnownPlaces.LastKnownPosition = Vector3.UnitZ;
Require(paths.ShallCalcNewPath(10), "unmanaged actor can acquire new path");
paths.Enemy.KnownPlaces.LastKnownPosition = Vector3.UnitY;
Require(!paths.ShallCalcNewPath(10.2f) && !paths.ShallCalcNewPath(12), "legacy throttle for unmanaged actor");

var ray = Rays.Create(new(1,1,1), new(1,4,5), true);
Require(ray.Range == 5 && Math.Abs(ray.Direction.Length()-1)<0.0001f, "full normalized path segment");
Require(ray.Start + ray.Direction*ray.Range == new Vector3(1,4,5), "ray ends at requested node");
var empty = Rays.Create(Vector3.One, Vector3.One, true);
Require(empty.Range==0 && empty.Direction==Vector3.Zero, "coincident path endpoints");
Require(Rays.Create(Vector3.Zero, Vector3.UnitX*12, false).Range==1, "unmanaged ray unchanged");

var clock = new MovementSampleClock();
Require(clock.Elapsed(1, true, .02f)==0, "initial sample");
Require(Math.Abs(clock.Elapsed(1.05, true, .02f)-.05f)<.00001f, "elapsed time");
Require(clock.Elapsed(5, true, .02f)==.25f, "long pause");
Require(clock.Elapsed(4, true, .02f)==0, "clock reversal");
Require(clock.Elapsed(5, false, .02f)==.02f && clock.Elapsed(6, true, .02f)==0, "ownership change");
Require(clock.Elapsed(double.NaN, true, .02f)==.02f, "invalid sample");
var oldHearing = new Impact();
var newHearing = new Impact();
foreach (var buffer in oldHearing.Buffers) buffer.Add(new());
foreach (var buffer in newHearing.Buffers) buffer.Add(new());
oldHearing.Dispose();
Require(oldHearing.Buffers.All(b=>b.Count==0) && newHearing.Buffers.All(b=>b.Count==1),"World teardown clears only its own pending perception reports");
newHearing.Dispose();
var edge = new Edge();
edge.UpdateSampleEdge(true,.35f,0); Require(!edge.OffSampleEdge,"exact entry boundary");
edge.UpdateSampleEdge(true,.29f,.22f); Require(edge.OffSampleEdge,"horizontal displacement on both axes");
edge.UpdateSampleEdge(true,0,.26f); Require(edge.OffSampleEdge,"edge hysteresis");
edge.UpdateSampleEdge(true,.25f,0); Require(!edge.OffSampleEdge,"back on the mesh");
edge.UpdateSampleEdge(true,0,.40f);
edge.UpdateSampleEdge(false,4,0); Require(!edge.OffSampleEdge,"lost NavMesh sample invalidates the old hit");
var manager=new BotManagerComponent();
BotManagerComponent.Instance=manager;
var impact=new Impact();
impact.Init();
manager.BotHearing.Fire();
Require(impact.Hits==1,"first world impact delivered");
BotManagerComponent.Instance=new BotManagerComponent();
var replacement=new Impact(); replacement.Init();
impact.Dispose(); impact.Dispose();
manager.BotHearing.Fire(); BotManagerComponent.Instance.BotHearing.Fire();
Require(impact.Hits==1 && replacement.Hits==1,"late or duplicate disposal only removes the old publisher");
var active=BotManagerComponent.Instance;
BotManagerComponent.Instance=null; replacement.Dispose(); active.BotHearing.Fire();
Require(replacement.Hits==1 && PlayerComponent.Subscribers==0,"teardown after world release");
var missing=new Impact(); missing.Init(); missing.Dispose();
Require(PlayerComponent.Subscribers==0,"absent dispatcher still detaches local player events");
var doors=new Doors();
var leaf=new Collider {ParentDoor=new Door()};
Require(doors.IsDoorCover(leaf) && doors.IsDoorCover(leaf) && leaf.Probes==1,"leaf cached per collider");
var frame=new Collider(); var siblingDoor = new Door(); siblingDoor.transform.position=Vector3.UnitX;
var parent = new FakeTransform(); parent.Children.Add(new FakeTransform{Door=siblingDoor}); frame.transform.parent=parent;
Require(doors.IsDoorCover(frame),"frame next to the door");
var wall=new Collider(); wall.transform.parent=parent; wall.bounds.center=new Vector3(3,0,0);
Require(!doors.IsDoorCover(wall) && !doors.IsDoorCover(null),"unrelated wall and missing collider");
var wounds = new Wounds();
wounds.Status(ETagStatus.Dying); wounds.Bot.Talk.CanTalk=false;
Require(!wounds.Tick() && EFTMath.Rolls==0,"muted voices consume no wound roll");
wounds.Bot.Talk.CanTalk=true; wounds.Bot.Squad.BotInGroup=true;
Require(!wounds.Tick() && EFTMath.Rolls==0,"group withholds roll");
wounds.Bot.Squad.BotInGroup=false;
Require(!wounds.Tick() && !wounds.Tick() && EFTMath.Rolls==1,"failed roll stays consumed for this wound");
wounds.Status(ETagStatus.BadlyInjured);
Require(!wounds.Tick() && EFTMath.Rolls==1,"severity change is the same wound");
wounds.Status(ETagStatus.Healthy); wounds.Status(ETagStatus.Dying); EFTMath.Result=true;
Require(wounds.Tick() && wounds.Bot.Talk.Count==1 && EFTMath.Rolls==2,"heal then new wound");
Time.time+=40;
Require(!wounds.Tick() && EFTMath.Rolls==2,"elapsed cooldown cannot reroll the same wound");
Console.WriteLine($"{checks} native correction checks passed.");

internal sealed class Target { public bool EnemyKnown=true, IsCurrentEnemy=true; public Places KnownPlaces=new(); }
internal sealed class Places { public Vector3? LastKnownPosition; }
internal class Actor { public Vector3 Position; public bool Owned=true; }
internal static class TacticalRoleScope { public static bool OwnsNativeCorrections(Actor bot) => bot.Owned; }
internal sealed class PathCorners { public void ClearCorners() { } }
internal partial class Paths
{
    internal Target Enemy = new();
    internal Actor Bot = new();
    private Vector3? _enemyLastPosChecked;
    private Vector3 _botLastPosChecked;
    private float _calcPathTime, PathLength, DistanceToEnemyPositionFromLastCorner;
    private int PathCornerCount;
    private PathCorners PathToEnemy = new();
    private bool isEnemyInRange() => false;
    private float calcDelayOnDistance() => 1;
}
internal readonly record struct QueryParameters;
internal readonly record struct RaycastCommand(Vector3 Start, Vector3 Direction, QueryParameters Query, float Range);
internal partial class Rays
{
    internal static RaycastCommand Create(Vector3 from, Vector3 to, bool owned) => PathRay(from,to,new(),owned);
}
