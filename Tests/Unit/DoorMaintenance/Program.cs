using SAIN.SAINComponent.Classes.Mover;
using EFT.Interactive;

int checks = 0;
void Check(bool value,string name) { if (!value) throw new Exception(name); checks++; }
var monitor = new DoorStallMonitor();
DoorObservation Sample(float t,float angle=5,bool coherent=false,bool busy=false,bool safe=true,bool enabled=true) =>
    monitor.Sample(0,t,angle,coherent,enabled,busy,safe,.25f,1.2f,.5f,5,8);
Check(Sample(0,coherent:true) == DoorObservation.Completed,"native already coherent");
Check(Sample(0,enabled:false) == DoorObservation.Ended,"disabled");
for (int i=0;i<5;i++) Check(Sample(i*.25f)==DoorObservation.Waiting,"suspicion delay");
Check(Sample(1.25f)==DoorObservation.Stalled,"stable and proven");
monitor.MarkRequested();
Check(Sample(1.5f,coherent:true)==DoorObservation.Recovered,"repair confirmed separately");
Check(Sample(1.5f)==DoorObservation.Ended,"no second repair");
monitor = default;
for (int i=0;i<20;i++) Check(Sample(i*.25f,angle:i)==DoorObservation.Waiting,"moving angle");
Check(Sample(5,angle:20)==DoorObservation.Replan,"no observations establish a frozen angle");
monitor = default;
for (int i=0;i<52;i++) Check(Sample(i*.25f,busy:true)==DoorObservation.Waiting,"occupied animation grace");
Check(Sample(13,busy:true)==DoorObservation.Replan,"reconsider without moving occupied leaf");
monitor = default;
for (int i=0;i<20;i++) Check(Sample(i*.25f,safe:false)==DoorObservation.Waiting,"unknown synchronization");
Check(Sample(5,safe:false)==DoorObservation.Replan,"unknown synchronization times out");
monitor = default;
Check(Sample(0)==DoorObservation.Waiting && Sample(2)==DoorObservation.Waiting,"missed physics resets stability");
Check(Sample(1)==DoorObservation.Ended && Sample(float.NaN)==DoorObservation.Ended,"invalid clock");
Check(!DoorMotion.Reversed(0,90,90) && DoorMotion.Reversed(0,90,-90),"reverse leaf sign");
Check(DoorMotion.Reversed(350,80,260) && DoorMotion.Away(350,80)==260,"wrap");
Check(DoorMotion.At(90,-90,.25,.5)==0 && DoorMotion.At(90,-90,2,.5)==-90,"bounded interpolation");
Check(DoorMotion.TrySweepHeights(.25f, 2.25f, out var lower, out var upper)
    && lower - DoorMotion.SweepRadius > .25f && upper + DoorMotion.SweepRadius < 2.25f,
    "Factory handle-height hinge: capsule stays inside the panel, clear of the lintel and floor");
Check(DoorMotion.TrySweepHeights(6.25f, 8.25f, out var upstairsLow, out var upstairsHigh)
    && Math.Abs(upstairsLow - lower - 6) < .001f && Math.Abs(upstairsHigh - upper - 6) < .001f,
    "the sample follows the collider on another floor");
Check(!DoorMotion.TrySweepHeights(1, 1.1f, out _, out _) && !DoorMotion.TrySweepHeights(2, 1, out _, out _)
    && !DoorMotion.TrySweepHeights(float.NaN, 2, out _, out _), "ambiguous bounds cannot authorize a sweep");
Check(DoorRouteGeometry.Blocks(0,-1,0,1,-1,0,1,0),"crossing");
Check(DoorRouteGeometry.Blocks(0,.29f,1,.29f,0,0,1,0),"capsule touches panel");
Check(!DoorRouteGeometry.Blocks(0,.31f,1,.31f,0,0,1,0),"parallel route clears panel");
Check(DoorRouteGeometry.Blocks(0,0,0,0,0,0,1,0),"endpoint");
Check(DoorRouteGeometry.Blocks(float.NaN,0,0,0,0,0,1,0),"unknown geometry");
var leaf = new Door();
var link = new NavMeshDoorLink { Door = leaf, OpenLeafCarvesNavMesh = true };
Check(!link.ShallInteract() && DoorOpener.CanClosePhysicalLeaf(leaf, link), "a physical open leaf remains closable while its link is carved");
link.OpenLeafCarvesNavMesh = false;
Check(link.ShallInteract() && DoorOpener.CanClosePhysicalLeaf(leaf, link), "a physical leaf remains closable before carving");
Check(!DoorOpener.CanClosePhysicalLeaf(leaf, null) && !DoorOpener.CanClosePhysicalLeaf(leaf, new NavMeshDoorLink { Door = new Door() }), "missing or rebound link");
foreach (var state in new[] { EDoorState.Shut, EDoorState.Interacting, EDoorState.Locked, EDoorState.Breached })
{
    leaf.DoorState = state;
    Check(!DoorOpener.CanClosePhysicalLeaf(leaf, link), $"cannot close a leaf in state {state}");
}
leaf.DoorState = EDoorState.Open;
leaf.NoInteractionsAllowed = true;
Check(!DoorOpener.CanClosePhysicalLeaf(leaf, link), "interactions disabled");
leaf.NoInteractionsAllowed = false;
leaf.FallbackState = EDoorState.Locked;
Check(!DoorOpener.CanClosePhysicalLeaf(leaf, link), "locked fallback");
var observers = new DoorMaintenanceObservers();
int failed = 0, delivered = 0;
Action<string,string,string> broken = (_,_,_) => { ++failed; throw new NullReferenceException("fixture subject"); };
Action<string,string,string> healthy = (_,_,_) => delivered++;
observers.Subscribe(broken);
observers.Subscribe(healthy);
for (int i = 0; i < 138; ++i) observers.Publish("C05", null, "disabled");
Check(failed == 1 && delivered == 138, "a broken first subscriber is disconnected and later subscribers keep receiving events");
Check(Logger.Warnings.Count == 1 && Logger.Warnings[0].Contains("fixture subject"), "the first diagnostic includes the exception");
observers.Subscribe(broken);
observers.Publish("C05", null, "disabled");
Check(failed == 2 && delivered == 139 && Logger.Warnings.Count == 1, "an explicit resubscription cannot flood the log");
long bytes = GC.GetAllocatedBytesForCurrentThread();
for (int i = 0; i < 1_000; ++i) observers.Publish("C05", "door", "disabled");
Check(GC.GetAllocatedBytesForCurrentThread() == bytes, "publishing to stable observers allocates nothing");
observers.Unsubscribe(healthy);
observers.Publish("C05", "door", "disabled");
Check(delivered == 1139, "unsubscription releases the callback");
Console.WriteLine($"{checks} door recovery, swing, route and observer assertions passed.");

internal static class Logger
{
    internal static readonly List<string> Warnings = new();
    internal static void LogWarning(string message) => Warnings.Add(message);
}
