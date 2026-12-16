using System.Numerics;

int checks=0;
void Check(bool ok,string detail) { if(!ok) throw new Exception(detail); checks++; }
var a=new Enemy(); var p=new Probe();
p.Clock(false,true,1,1);
p.Bot.Decision.CurrentCombatDecision=ECombatDecision.Freeze;
p.Clock(false,false,39,2);
Check(p._holdSince==1 && p._bannedHoldStamp<0,"Replaced enemy while still frozen");
p.Select(new Rank((CombatTactic.Hold,20)),a,40,false,false,out _);
p.Clock(false,false,41,3);
Check(p._holdSince==1 && p._bannedHoldStamp==3,"Declined choice cannot renew 40 seconds");
p.Bot.Decision.CurrentCombatDecision=ECombatDecision.None;
p.Clock(false,false,42,3);
Check(p._holdSince<0,"Leaving the hold resets the clock");
var failed=new Probe();
a.KnownPlaces.TimeLastKnownUpdated=1535.4f;
Check(!failed.Select(new Rank((CombatTactic.Search,30),(CombatTactic.Flank,29)),a,1580,false,false,out _) &&
    failed.RefusalStamp==a.KnownPlaces.TimeLastKnownUpdated,"Refusals use the same evidence clock as the contact watcher");
var order=new Rank((CombatTactic.Push,20.001),(CombatTactic.Cover,20.0009));
var seen=new List<(CombatTactic,double,string)>();
p.UtilityEvaluated+=(id,t,score,outcome)=>throw new Exception("injected failing observer");
void Observe(string id, CombatTactic t, double score, string outcome) => seen.Add((t,score,outcome));
p.UtilityEvaluated+=Observe;
p.Offers[CombatTactic.Cover]=ECombatDecision.SeekCover;
Check(p.Select(order,a,1,true,false,out var d) && d==ECombatDecision.SeekCover && seen.Count==2,"Unavailable push falls through");
p.Offers[CombatTactic.Push]=ECombatDecision.Shoot;
Check(p.Select(order,a,1.1f,true,false,out d) && d==ECombatDecision.Shoot && seen.Last().Item2==20.001,"Same full precision ranking, native capability changed");
p.UtilityEvaluated-=Observe;
int beforeDetach=seen.Count;
var floor=new Rank((CombatTactic.Search,5));
p.Offers[CombatTactic.Search]=ECombatDecision.Search;
Check(!p.Select(floor,a,5,false,false,out _),"Hidden floor is inclusive");
Check(seen.Count==beforeDetach,"Detached replay consumers no longer receive choices");
p.Offers.Clear(); p.Offers[CombatTactic.Hold]=ECombatDecision.Freeze;
foreach(var (lower,wanted) in new[]{(18d,true),(17.999d,false)}) {
    var trial=new Probe(); trial.Offers[CombatTactic.Hold]=ECombatDecision.Freeze;
    Check(trial.Select(new Rank((CombatTactic.Search,30),(CombatTactic.Hold,lower)),a,10,false,false,out _)==wanted,"Twelve point cutoff "+lower);
}
var carry=new Probe();carry.Offers[CombatTactic.Search]=ECombatDecision.Search;
var routeRank=new Rank((CombatTactic.Search,25),(CombatTactic.Hold,-1));
Check(carry.Select(routeRank,a,10,false,false,out d),"Initial hidden action");
carry.Bot.Decision.CurrentCombatDecision=d;
carry.Offers.Clear();
Check(carry.Select(routeRank,a,11.99f,false,false,out d) && d==ECombatDecision.Search && carry._lastAcceptedAt==10,"Transient refusal");
Check(!carry.Select(routeRank,a,12,false,false,out _),"No renewal after two seconds");
var path=a.Path; path.PathToEnemyStatus=NavMeshPathStatus.PathPartial; path.PathCornerCount=3;
Array.Fill(path.PathCorners,new Vector3(999,0,0));path.PathCorners[2]=new Vector3(2,0,0);
var reader=new Route();Check(reader.Arrived(a),"Last logical corner at two metres");
path.PathCorners[2].X=2.001f;Check(!reader.Arrived(a),"Outside partial path radius");
path.PathCornerCount=0;Check(!reader.Arrived(a),"No last corner");
var care=new Care();var b=new Enemy(); Time.time=125;
foreach(var distance in new[]{29.99f,30,30.01f})
foreach(var age in new[]{4.99f,5,5.01f})
foreach(var known in new[]{119.99f,120,120.01f}) {
    a.TimeSinceLastKnownUpdated=known;
    a.Hearing.Report(new(SAINSoundType.FootStep,new(distance,0,0)),125-age);
    b.Hearing.Report(new(SAINSoundType.Other,Vector3.Zero),125);
    Check(care.Threat(new[]{b,a})==(distance<30 && age<5 && known<=120),"Personal sound boundaries");
}
a.TimeSinceLastKnownUpdated=0;
a.Hearing.Report(new(SAINSoundType.Sprint,Vector3.Zero),125);
Check(care.Threat(new[]{a,b}),"Newer sound from another opponent cannot erase the sprint");
a.Hearing.Report(new(SAINSoundType.Other,Vector3.Zero),125);
Check(!care.Threat(new[]{a,b}),"Same opponent's new sound replaces the sprint");
foreach(var distance in new[]{8,8.01f,44.99f,45})
foreach(var age in new[]{20f,20.01f})
foreach(var length in new[]{9.99f,10f})
foreach(var health in new[]{.35f,.351f})
foreach(var has in new[]{false,true}) {
    p.BotOwner.WeaponManager.Grenades.HaveGrenade=has;
    p.c.KnownDistance=distance;p.c.ContactAge=age;p.c.PathLength=length;p.c.Health=health;
    p.Eligibility();
    Check(p.c.GrenadeReady==(has && distance>8 && distance<45 && age<=20 && length>=10 && health>.35f),"Grenade eligibility");
}
var grenade=new Rank((CombatTactic.Grenade,55),(CombatTactic.Search,40));
p.Offers.Clear();p.Offers[CombatTactic.Grenade]=ECombatDecision.ThrowGrenade;
Check(p.Select(grenade,a,16,false,false,out d) && d==ECombatDecision.ThrowGrenade,"Initial native offer");
p.Offers.Clear();p.Offers[CombatTactic.Search]=ECombatDecision.Search;
Check(p.Select(grenade,a,16.1f,false,false,out d) && d==ECombatDecision.Search && grenade.Score(CombatTactic.Grenade)==55,"Expired offer on a cached ranking");
var medicalProbe = new Probe();
var bag = medicalProbe.Bot.Player.Inventory;
foreach (bool visibleContact in new[] { false, true })
foreach (bool inCover in new[] { false, true })
foreach (double health in new[] { .35, .351 })
foreach (bool needsCare in new[] { false, true })
foreach (bool hasKit in new[] { false, true })
{
    medicalProbe.BotOwner.Medecine.FirstAid.Damaged = needsCare;
    medicalProbe.BotOwner.Medecine.FirstAid.HaveSmth2Use = true;
    bag.Contents = hasKit ? [new MedKit()] : [new Item()];
    int before = bag.Reads;
    bool expectedRead = !visibleContact && !inCover && health <= .35 && needsCare;
    if (medicalProbe.RetreatStock(visibleContact, inCover, health) != (expectedRead && hasKit) ||
        bag.Reads - before != (expectedRead ? 1 : 0)) throw new Exception("Retreat inventory lookup");
    checks++;
}
medicalProbe.BotOwner.Medecine.FirstAid.HaveSmth2Use = false;
medicalProbe.BotOwner.Medecine.SurgicalKit.HaveWork = true;
bag.Contents = [new Item { Component = new MedKitComponent() }];
if (!medicalProbe.RetreatStock(false, false, .1)) throw new Exception("Surgical kit component");
bag.Contents = [];
if (medicalProbe.RetreatStock(false, false, .1)) throw new Exception("Consumed medical stock");
checks += 2;
Console.WriteLine($"{checks} production arbitration, path and per-opponent hearing checks passed.");

var handoff=new Probe();var log=new List<string>();
handoff.ActionObserved+=(t,f,stage,action)=>throw new InvalidOperationException("failing reader");
handoff.ActionObserved+=(t,f,stage,action)=>log.Add(stage);
handoff._lastReportedCover=new object();
handoff.Request(a);
Check(handoff._lastReportedCover==null,"new intent forgets the old cover receipt");
var retainedPoint=handoff._lastReportedCover=new object();
handoff.Request(a);
Check(ReferenceEquals(retainedPoint,handoff._lastReportedCover),"repeated native decision retains its previous receipt");
handoff.ObserveNativeDecision(a,ECombatDecision.SeekCover,ESquadDecision.None,ESelfActionType.None);
handoff.ObserveNativeDecision(a,ECombatDecision.SeekCover,ESquadDecision.None,ESelfActionType.Medical);
Check(!handoff.Owns() && log.SequenceEqual(new[]{"requested","accepted","released","returned","native-decision"}),"Accepted once, foreign medical priority releases motion");
log.Clear();handoff.Request(a);Time.frameCount++;
handoff.ObserveNativeDecision(a,ECombatDecision.SeekCover,ESquadDecision.None,ESelfActionType.None);
Check(!handoff.Owns() && log.SequenceEqual(new[]{"requested","rejected","returned","native-decision"}),"Same choice in next frame is not an acceptance");
log.Clear();handoff.Request(a);handoff.ObserveNativeDecision(new Enemy(),ECombatDecision.SeekCover,ESquadDecision.None,ESelfActionType.None);
Check(!handoff.Owns() && log.SequenceEqual(new[]{"requested","rejected"}),"Changed enemy discards old request");
log.Clear();handoff.Request(a);handoff.ObserveNativeDecision(a,ECombatDecision.SeekCover,ESquadDecision.Other,ESelfActionType.None);
Check(!handoff.Owns() && !log.Contains("accepted"),"Squad overrides the same solo choice");
Console.WriteLine("Four failing-observer and native handoff sequences passed.");
