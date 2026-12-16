using SAIN.Layers;
using SAIN.SAINComponent.Classes.Info;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.Decision;

int passed = 0;
void Check(bool ok, string detail)
{
    if (!ok) throw new InvalidOperationException(detail);
    passed++;
}

Check(TreatmentStartWatch.Blocker(false,true,false,true,true) == "shelter","An assigned cover point alone does not start first aid");
Check(TreatmentStartWatch.Blocker(false,true,true,false,false) == null,"Safe walking first aid does not require arrival");
Check(TreatmentStartWatch.Blocker(true,true,true,false,true) == "shelter","Surgery cannot start on approach");
Check(TreatmentStartWatch.Blocker(true,true,true,true,false) == "unsafe area","Unsafe surgery never owns the action");
Check(TreatmentStartWatch.Blocker(true,true,true,true,true) == null,"Safe surgery can start at the destination");
Check(TreatmentStartWatch.Blocker(false,false,true,true,true) == "hands","Busy hands cannot accept a treatment request");
var requests = new TreatmentStartWatch();
requests.Begin(671, false);
Check(!requests.TimedOut(672.9f,false,false),"Brief first aid preparation is allowed");
Check(requests.TimedOut(673,false,false) && !requests.Ready(675,false),"A refused kit cannot bounce back on the next decision");
Check(requests.Ready(673,true) && requests.Ready(676,false),"Independent retries recover");
requests.Begin(795,true);
Check(!requests.TimedOut(798.9f,true,false),"Allow the native kit to start");
Check(requests.TimedOut(799,true,false) && !requests.Ready(805,true),"Unstarted surgery cannot hold the bot for a minute");
Check(requests.Ready(799,false) && requests.Ready(807,true),"First aid remains available after a surgical refusal");
requests.Begin(1207,true);
Check(!requests.TimedOut(1208,true,true) && !requests.TimedOut(1223,true,false),"Do not interrupt a real operation");
requests.Begin(271,false);
Check(!requests.TimedOut(272,false,true) && !requests.TimedOut(279,false,true),"A long first aid animation owns the hands");
Check(requests.Started && !requests.TimedOut(280,false,false),"Completion releases the decision without a failed attempt");
requests.Begin(281,false);
Check(!requests.Started,"A fresh request must reach the hands again");

var window = new AfterContactWindow();
window.ObserveCombat(10);
window.ObserveCombat(11.49f);
Check(!window.Available(12,false,false),"Brief encounter does not trigger recovery");
window.ObserveCombat(11.5f);
window.LeaveCombat();
Check(window.Available(25.49f,false,false),"Ordinary recovery before 14 s");
Check(!window.Available(25.5f,false,false),"Ordinary recovery expires at 14 s");
Check(window.Available(71.49f,true,false) && window.Available(71.49f,false,true),"Medical or sound extends the window");
Check(!window.Available(71.5f,true,true),"60 s absolute limit");
foreach (var (persona,chance) in new (string,float)[] { ("Wreckless",85),("GigaChad",80),("Chad",65),("Normal",40),
    ("Timmy",30),("Rat",10),("SnappingTurtle",10),("Coward",0) })
foreach (bool injured in new[] {false,true})
{
    float threshold = chance*(injured?.2f:1f);
    window.Begin(12,persona,20f,injured,threshold,3);
    Check(!window.Inspect,persona+" at chance boundary");
    if (threshold==0) continue;
    window.Begin(12,persona,20f,injured,threshold-.01f,6);
    Check(window.Inspect,persona+" below chance boundary");
}
foreach (float dist in new[] {4f,4.01f,39.99f,40f})
{
    window.Begin(12,"Chad",dist,false,0,3);
    Check(window.Inspect==(dist>4 && dist<40),"Inspection distance "+dist);
}
window.Hear(14);
Check(!window.Inspect && window.Watching(17) && !window.Watching(17.01f),"Noise cancels advance and renews watch");
window.RenewWatch(16,6);
Check(window.Watching(22) && !window.Watching(22.01f),"Arrival at cover starts a new watch");
window.Finish();
Check(!window.Available(20,true,true),"Closed episode cannot restart");
Check(AfterContactWindow.Reload(20,30) && !AfterContactWindow.Reload(21,30) && !AfterContactWindow.Reload(0,0),"70 percent reload threshold");
Check(!AfterContactWindow.Regroup(625) && AfterContactWindow.Regroup(626),"25 m regroup threshold");
bool Reload(double age, double distance) => CombatCareChoice.RankReload(.4,false,false,age,distance,false,false,false).ReloadBeforeHold;
Check(!Reload(1.99,24.99) && Reload(2,24.99) && Reload(1.99,25),"Just-hidden contact affects reload");
Check(CombatCareChoice.RankReload(0,true,false,0,10,false,false,false).PistolFirst,"Loaded sidearm beats immediate reload near a visible opponent");
Check(!CombatCareChoice.RankReload(0,true,false,0,30,false,false,false).PistolFirst,"Thirty metres is outside the visible pistol scoring window");
var noScore=CombatCareChoice.RankReload(0,false,false,0,30,false,false,false);
Check(noScore.PistolFallback(true,true,30) && !noScore.PistolFallback(true,true,30.01),"An empty weapon with no reload can use the sidearm up to 30 m");
Check(!noScore.PistolFallback(false,true,30) && !noScore.PistolFallback(true,false,30),"Empty-weapon fallback requires both an empty gun and a recent contact");
Check(CombatCareChoice.AmmoRatio(1,10)==.1 && CombatCareChoice.AmmoRatio(24,30)==.8,"Round counts preserve the 10 and 80 percent boundaries");
for (int update=0;update<240;update++)
    if (AcceptedWeaponReturn.Observe(false,true,false,true)!=ReturnObservation.Pending)
        throw new Exception("Slow rifle draw lost its pending request");
Check(AcceptedWeaponReturn.Observe(true,false,false,true)==ReturnObservation.Pending &&
      AcceptedWeaponReturn.Observe(true,true,false,true)==ReturnObservation.Ready,"Wait through equip animation, then recognize the actual ready rifle");
Check(AcceptedWeaponReturn.Observe(false,true,true,true)==ReturnObservation.Superseded &&
      AcceptedWeaponReturn.Observe(false,false,false,false)==ReturnObservation.Superseded,"Release a replaced hand item or a removed rifle");
var care = new CombatCareChoice { Health=.35, Meds=2, Quiet=20, Distance=35, SinceHit=0 };
Check(care.Choose(false,true,false)==ESelfActionType.Stims,"An urgent stim can win immediately after a hit");
care.Health=.7;
Check(care.Choose(false,true,false)==ESelfActionType.None,"Mild injury alone cannot justify a stim");
care.SinceHit=5;
Check(care.Choose(true,false,false)==ESelfActionType.FirstAid,"Treat when safe");
care.Footsteps=true;
Check(care.Choose(true,false,false)==ESelfActionType.None,"Recent nearby footsteps can postpone treatment");
Console.WriteLine($"{passed} Hard boundary checks passed.");
#if DONOR
Oracle.Compare();
#endif
