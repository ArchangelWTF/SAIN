using EFT.Ballistics;
using SAIN.Components;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.SubComponents.CoverFinder;
using UnityEngine;

int checks=0;
void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
var b=new BotComponent { Supported=false };
var c=b.Cover;
var seek=b.CurrentAction=new SAIN.Layers.Combat.Solo.Cover.SeekCoverAction();
var origin=c.CoverInUse=new CoverPoint { CoverHeight=1 };
var second=new CoverPoint { CoverHeight=1.5f,Position=new(2,0,0) };
c.CoverPoints.Add(second);
Check(c.WaitForShiftCandidate(),"ordinary scav holds native seek when nearest higher point is too close");
second.Position=new(3,0,0);Check(!c.WaitForShiftCandidate(),"next native evaluation sees newly eligible point");
b.CurrentCombatDecision=ECombatDecision.ShiftCover;
c.RememberShift(seek);c.CoverInUse=null;
object shift=new object();Time.frameCount++;c.BindShift(shift);b.CurrentAction=shift;
Check(ReferenceEquals(c.TakeShiftOrigin(shift),origin) && c.TakeShiftOrigin(shift)==null,"seek origin consumed once");
foreach(var change in new[]{"target","action","time","external","end"})
{
    b.CurrentAction=seek;c.CoverInUse=origin;b.Allowed=true;c.RememberShift(seek);c.CoverInUse=null;
    if(change=="target")b.GoalEnemy=new();
    if(change=="action")b.CurrentAction=new object();
    if(change=="time")Time.frameCount+=2;
    if(change=="external")b.Allowed=false;
    c.BindShift(shift);b.CurrentAction=shift;if(change=="end")c.ClearShift();
    Check(c.TakeShiftOrigin(shift)==null,"reject stale shift "+change);
}
b.Supported=b.Allowed=true;var foe=b.GoalEnemy=new Enemy {LastKnownPosition=new(0,0,8)};b.Enemies["threat"]=foe;
var hit=new DamageInfo { Player=new(){ProfileId="threat"},Direction=Vector3.forward };
void Arm(){
    Time.time+=5; Time.frameCount++;c.CoverPoint_MovingTo=null;c.CoverInUse=origin;
    origin.Hit=true;if(!origin.Spotted) {origin.Hit=true;Check(origin.Spotted,"renew exposed origin");}
    c.Hit(hit);Time.frameCount++;c.Hit(hit);
}
Arm();Check(!c.CanKeepCover(origin),"repeated hit invalidates this exact cover");
Physics.Protected=point=>point.x< -4;
Check(!c.Tick(),"postpone open escape until protected side evaluated");
Time.frameCount++;Check(c.Tick() && b.Starts==1 && b.ActivePath.Destination.x< -4,"choose protected route");
b.Position=new(1,0,0);Time.frameCount++;Check(c.Tick() && b.Reports==1,"replay requires real movement");
c.CoverPoint_MovingTo=second;Check(!c.Tick() && b.Starts==1,"new native cover releases the fallback immediately");
b.Position=Vector3.zero;Arm();c.CoverPoint_MovingTo=second;
Check(!c.Tick() && b.Starts==1,"simultaneous alternate cover prevents escape request");
var marker=new CoverPoint { Hit=true };Time.time=60;Check(marker.Spotted,"native marker starts");
Time.time=62;Check(marker.Spotted,"inclusive native 2 seconds");
Time.time=62.01f;Check(!marker.Spotted,"native marker expires after 2 seconds");
b.CurrentSelfDecision=ESelfActionType.Surgery;b.Position=Vector3.zero;
var med=new CoverPoint();c.CoverPoint_MovingTo=null;
foreach(var change in new[]{"valid","refused","replacement","walked-away","bad","spotted","cancel"})
{
    b.CurrentSelfDecision=ESelfActionType.Surgery;b.Position=Vector3.zero;
    med=new CoverPoint();c.CoverPoint_MovingTo=null;c.CoverInUse=med;c.RememberMedicalCover();c.CoverInUse=null;
    if(change=="refused")c.ClearMedicalCover();
    if(change=="replacement")c.CoverPoint_MovingTo=second;
    if(change=="walked-away")b.Position=new(4,0,0);
    if(change=="bad")med.IsBad=true;
    if(change=="spotted")med.Hit=true;
    if(change=="cancel")b.CurrentSelfDecision=ESelfActionType.None;
    Check(ReferenceEquals(c.MedicalCoverAtFeet(),med)==(change=="valid"),"medical handoff "+change);
    if(change=="replacement"){c.CoverPoint_MovingTo=null;Check(c.MedicalCoverAtFeet()==null,"superseded medical origin cannot return");}
}
var patient = new BotComponent();
var threat = patient.GoalEnemy = new Enemy {LastKnownPosition=new(18,0,0)};
var medic = patient.Cover;
Check(!medic.CanStartTreatmentHere(), "open ground during contact");
medic.CoverInUse = new CoverPoint();
Check(!medic.CanStartTreatmentHere(), "a selected point alone cannot authorize treatment");
Physics.Obstructed=(from,dir,range,mask)=>dir.x>0 && range<=3 && mask==1 && from.y<1.4f;
Check(!medic.CanStartTreatmentHere(), "head above low cover");
Physics.Obstructed=(from,dir,range,mask)=>dir.x>0 && range<=3 && mask==1;
Check(medic.CanStartTreatmentHere(), "head and torso behind nearby solid cover");
medic.CoverInUse=null;
medic.CoverPoint_MovingTo=new CoverPoint {Position=new(9,0,0)};
Check(!medic.CanStartTreatmentHere(), "still walking to the selected shelter");
medic.CoverPoint_MovingTo.Position=patient.Position;
Check(medic.CanStartTreatmentHere(), "arrived and sheltered");
var flank=new Enemy {LastKnownPosition=new(-8,0,0)};
patient.Enemies["flank"]=flank;
Check(!medic.CanStartTreatmentHere(), "second opponent with a clear angle");
flank.TimeSinceLastKnownUpdated=31;
Check(medic.CanStartTreatmentHere(), "old secondary contact expires");
flank.IsVisible=true;
Check(!medic.CanStartTreatmentHere(), "visible secondary opponent even with stale coordinates");
flank.IsVisible=false; patient.IsUnderFire=true;
Check(!medic.CanStartTreatmentHere(), "incoming fire");
patient.IsUnderFire=false; patient.TimeSinceShot=0;
Check(!medic.CanStartTreatmentHere(), "hit just before treatment");
patient.TimeSinceShot=5;patient.GoalEnemy=null;medic.CoverPoint_MovingTo=null;
Check(!medic.CanStartTreatmentHere(new(-18,0,0)), "exposed after combat without a selected enemy");
Check(medic.CanStartTreatmentHere(new(18,0,0)), "physical shelter after handoff");
Check(medic.CanStartTreatmentHere(), "peaceful treatment with no known threat");
patient.Allowed=false;
Check(medic.CanStartTreatmentHere(new(-18,0,0)), "unowned bots retain baseline behaviour");
Console.WriteLine($"{checks} native seek/shift ownership, alternate cover, protected routes and exposure expiry checks passed.");
