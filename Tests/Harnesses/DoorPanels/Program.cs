using EFT.Interactive;
using SAIN.SAINComponent.Classes.Mover;
using UnityEngine;

int checks = 0;
void Expect(bool result, string description)
{
    checks++;
    if (!result) throw new Exception(description);
}
var door = new Door();
var leaf = new Collider { Parent = door };
door.CollisionColliders.Add(leaf);
Physics.World.Add(leaf);
for (int degrees = 0; degrees <= 90; degrees += 5)
{
    var angle = degrees * Math.PI / 180;
    leaf.Tip = new((float)Math.Cos(angle), 0, (float)Math.Sin(angle));
    Expect(!DoorPanelClearance.CanStandAt(door, leaf.Tip * .5f), $"physical panel at {degrees}");
    Expect(DoorPanelClearance.CanStandAt(door, new(3, 0, 3)), "clear floor");
    Expect(Physics.Buffer.All(c => c == null), "collider references released");
}
Expect(!DoorPanelClearance.CanStandAt(door, new(3, 3, 3)), "wrong floor");
Expect(DoorPanelClearance.CanStandAt(door, new(3, .4f, 3)), "step");
leaf.enabled = false;
Expect(!DoorPanelClearance.CanStandAt(door, new(3, 0, 3)), "disabled leaf");
var spare = new Collider { Parent = door };
door.Children.Add(spare);
Expect(DoorPanelClearance.CanStandAt(door, new(3, 0, 3)), "the active model stands in for a switched off one");
spare.gameObject.layer = 5;
Expect(!DoorPanelClearance.CanStandAt(door, new(3, 0, 3)), "a part on another layer is not a panel");
door.Children.Clear();
leaf.enabled = true;
leaf.isTrigger = true;
Expect(!DoorPanelClearance.CanStandAt(door, new(3, 0, 3)), "trigger leaf");
leaf.isTrigger = false;
var other = new Collider { Parent = new Door(), Root = new(3,0,3), Tip = new(4,0,3) };
Physics.World.Add(other);
Expect(!DoorPanelClearance.CanStandAt(door, new(3,0,3)), "neighboring leaf");
other.Root.y = other.Tip.y = 4;
Expect(DoorPanelClearance.CanStandAt(door, new(3,0,3)), "neighbor on another floor");
Expect(!DoorPanelClearance.IsClear(new(float.NaN, 0, 0)), "invalid destination");
var high = new Door();
var shelf = new Collider { Parent=high, Root=new(0,1.42f,0), Tip=new(1,1.42f,0) };
Physics.World.Clear(); Physics.World.Add(shelf);
Expect(DoorSwingSpace.NearestPhysicalLeaf(new(0,.35f,0),new(0,.35f,0),.55f,d=>true,out _)==null,"Clear knee probe");
Expect(DoorSwingSpace.NearestPhysicalLeaf(new(0,1f,0),new(0,1f,0),.55f,d=>true,out _)==high,"Physical chest obstruction");
var upstairs=new Collider { Parent=new Door(),Root=new(0,4,0),Tip=new(1,4,0) };
Physics.World.Insert(0,upstairs);
Expect(DoorSwingSpace.NearestPhysicalLeaf(new(0,1f,0),new(0,1f,0),.55f,d=>true,out _)==high,"Upstairs leaf cannot displace the physical obstruction");
Expect(DoorSwingSpace.NearestPhysicalLeaf(new(0,4.5f,0),new(0,4.5f,0),.55f,d=>true,out _)==upstairs.Parent,"Upstairs leaf valid on its own floor");
Expect(DoorSwingSpace.NearestPhysicalLeaf(new(0,1f,0),new(0,1f,0),.55f,d=>d!=high,out _)==null,"Released leaf cannot resolve to a different floor");
Physics.World.Clear();
for (int i = 0; i < 32; ++i) Physics.World.Add(new Collider());
Expect(!DoorPanelClearance.IsClear(new()), "saturated query");
Expect(Physics.Buffer.All(c => c == null), "saturated query releases references");
Physics.Unavailable = true;
Expect(!DoorPanelClearance.IsClear(new()), "missing physics");
Physics.Unavailable = false;
SAIN.SAINPlugin.LoadedPreset.GlobalSettings.General.Doors.CheckLiveDoorPanels = false;
Expect(DoorPanelClearance.IsClear(new()), "disabled feature");
Console.WriteLine($"{checks} door panel checks passed");
