using SAIN.SAINComponent.Classes.Mover;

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
Check(DoorRouteGeometry.Blocks(0,-1,0,1,-1,0,1,0),"crossing");
Check(DoorRouteGeometry.Blocks(0,.29f,1,.29f,0,0,1,0),"capsule touches panel");
Check(!DoorRouteGeometry.Blocks(0,.31f,1,.31f,0,0,1,0),"parallel route clears panel");
Check(DoorRouteGeometry.Blocks(0,0,0,0,0,0,1,0),"endpoint");
Check(DoorRouteGeometry.Blocks(float.NaN,0,0,0,0,0,1,0),"unknown geometry");
Console.WriteLine($"{checks} door recovery, swing and route assertions passed.");
