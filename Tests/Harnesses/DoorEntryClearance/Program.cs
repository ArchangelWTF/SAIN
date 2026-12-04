using EFT;
using EFT.Interactive;
using SAIN.SAINComponent.Classes.Mover;
using UnityEngine;

var owner = new Player();
var door = new Door();
Doorway.TryCreate(new(-.5f,0,0), new(.5f,0,0), 0, out var frame);
Vector3[] approach = [new(0,0,2),new(0,0,.8f)];
Vector3[] through = [approach[1],new(0,0,-2.5f)];
var self = new Collider(owner);
var leaf = new Collider(door);
var prop = new Collider(new object());
var other = new Collider(new Player());
int n = 0;
void Case(string label, Func<bool,float,int,Collider[]> hits, string expected, Vector3[] end=null)
{
    Physics.Calls.Clear();
    Physics.Results = hits;
    string actual=DoorEntryClearance.Check(owner,door,frame,approach,end??through);
    if (actual!=expected) throw new Exception($"{label}: got {actual ?? "clear"}");
    n++;
}
Case("only the owner's collider and intended door",(_,_,_)=>[leaf,self],null);
if (Physics.Calls.Count(c=>Math.Abs(c.radius-.08f)<.001f)!=6 || Physics.Calls.Count(c=>c.sweep)!=2)
    throw new Exception("Both route segments and the six native leaf orientations must be sampled");
Case("different actor standing at the destination",(_,_,_)=>[other],"entry-approach-or-exit-blocked");
Case("route intersects a scene object",(s,_,_)=>s?[prop]:[],"entry-corridor-blocked");
Case("another door in the swing",(s,r,_)=>!s && r<.1f?[new Collider(new Door())]:[],"entry-swing-blocked");
door.transform.parent.heading = 37f;
door.CloseAngle = -15f;
foreach (float nativeAngle in new[]{-15f, 27f, 90f})
{
    door.transform.heading = door.transform.parent.heading + nativeAngle;
    Physics.SwingTips.Clear();
    Case("moving leaf on a rotated frame",(_,_,_)=>[],null);
    for (int i=0;i<6;i++)
    {
        float sample = Mathf.Lerp(door.CloseAngle,door.OpenAngle,(i+1)/6f);
        var expected = new Rotation(37f+sample)*new Vector3(frame.HalfWidth*1.8f,0,0);
        var actual = Physics.SwingTips[i];
        if (Math.Abs(expected.x-actual.x)>.0001f || Math.Abs(expected.z-actual.z)>.0001f)
            throw new Exception("Sweep drifted with the animated leaf");
    }
}
Case("dense inner query retried",(_,_,size)=>size==24?Enumerable.Repeat(self,24).ToArray():[self],null);
Case("dense retry exposes a hidden obstacle",(_,_,size)=>size==24?Enumerable.Repeat(self,24).ToArray():[self,prop],"entry-approach-or-exit-blocked");
Case("fully saturated retry is inconclusive",(_,_,size)=>Enumerable.Repeat(self,size).ToArray(),"entry-approach-or-exit-blocked");
Case("nonfinite endpoint",(_,_,_)=>[],"entry-approach-or-exit-blocked",[new(float.NaN,0,0)]);
foreach (var (hits, clear) in new (Collider[],bool)[] { ([self], true), ([prop], false), ([leaf], false), ([other], false) })
{
    Physics.Results = (_,_,_)=>hits;
    if (DoorEntryClearance.IsMovementClear(owner,approach[0],approach[1]) != clear)
        throw new Exception("Recovery must honor every collider other than its own body, including doors and world geometry");
    n++;
}
Console.WriteLine($"{n} native door geometry cases passed");
