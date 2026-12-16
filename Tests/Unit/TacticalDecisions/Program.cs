using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.Decision;
using SAIN.Preset.Shared.Models.Preset.Personalities;
using SAIN.Preset.Shared.Personalities.BasePersonality.Categories;

var point = new LastSeenAngle<int>();
var target = new object();
var second = new object();
const ECombatDecision shoot = ECombatDecision.StandAndShoot, push = ECombatDecision.RushEnemy;
int checks = 0;
void Check(bool value) { if (!value) throw new Exception($"Failed check {checks + 1}"); checks++; }
double HoldScore(double radius, double distance, double longGun)
{
    var frame = new CombatContact { Health=1, Ammo=1, FreezeDistance=radius, KnownDistance=distance,
        PathLength=25, IdealRange=50, Long=longGun };
    var ranked = new CombatRanking();
    CombatUtilityScores.Hidden(ranked, frame, .5, 0, false);
    return ranked.Score(CombatTactic.Hold);
}
foreach (double radius in new[] {10d, 45d, 100d})
foreach (double weapon in new[] {0d, 1d})
{
    double inside = HoldScore(radius, radius - .01, weapon);
    double penalty = 35 * (1 - .6 * weapon);
    foreach (var (distance, expected) in new[] {(radius, 0d), (1.5 * radius, penalty / 2),
        (2 * radius, penalty), (2 * radius + 1, penalty)})
        if (Math.Abs(inside - HoldScore(radius, distance, weapon) - expected) > 1e-8)
            throw new Exception($"Ambush hold score at {distance} m with radius {radius} and long weapon {weapon}");
}
Console.WriteLine("24 ambush range boundaries passed across three radii and two weapon types.");
var personality = new PersonalityGeneralSettings();
Check(personality.GetContactTacticAggression(EPersonality.Chad) == .8);
Check(personality.GetContactTacticAggression(EPersonality.Rat) == .2);
personality.ContactTacticAggression = .125f;
Check(personality.GetContactTacticAggression(EPersonality.GigaChad) == .125);
personality.ContactTacticAggression = 0f;
Check(personality.GetContactTacticAggression(EPersonality.GigaChad) == 0);
personality.ContactTacticAggression = float.NaN;
Check(personality.GetContactTacticAggression(EPersonality.Coward) == 0);
bool Keep(float now, float age, float d, ECombatDecision action = shoot, bool threat = false) =>
    point.TryKeep(target, action, now, age, d, threat, false, 8, 45, .8f, 1.5f);
point.Observe(target, 10, 123, shoot);
Check(!point.TryAim(target, 10, out _));
Check(Keep(10.3f,.3f,8));
Check(point.TryAim(target,10.4f,out int pos) && pos == 123);
Check(!point.TryAim(second,10.4f,out _));
Check(!Keep(11,1,8));
point.Observe(target,20,456,shoot);
Check(Keep(21.3f,1.3f,20));
Check(!Keep(21.51f,1.51f,20));
point.Observe(target,30,123,push);
Check(!Keep(30.1f,.1f,20,push));
point.Observe(target,31,123,push);
Check(Keep(31.1f,.1f,4,push));
Check(!Keep(31.2f,.2f,4,push,true));
point.Observe(target,32,1,shoot);
Check(!Keep(32.1f,.1f,45.1f));
point.Observe(target,36,123,shoot);
Check(Keep(36.1f,.1f,10));
point.Observe(target,36.2f,789,shoot);
Check(!point.TryAim(target,36.21f,out _));
Console.WriteLine($"{checks} sight continuity checks passed.");

var rank = new CombatRanking();
var c = new CombatContact { Health=1, Ammo=1, Cqb=.5, IdealRange=30, FreezeDistance=45,
    KnownDistance=20, EnemyDistance=30, PathLength=20, ContactAge=5, CoverDistance=99 };
CombatUtilityScores.Hidden(rank,c,.5,0,false);
Check(rank.Count == 6);
var medicalContact = c;
medicalContact.Health = .35;
var medicalRank = new CombatRanking();
CombatUtilityScores.Hidden(medicalRank,medicalContact,.5,0,false);
double baseRetreat = medicalRank.Score(CombatTactic.FallBack);
medicalContact.MedicalRetreatBonus = true;
CombatUtilityScores.Hidden(medicalRank,medicalContact,.5,0,false);
Check(Math.Abs(medicalRank.Score(CombatTactic.FallBack)-baseRetreat-20)<.000001);
var search = rank.Score(CombatTactic.Search);
var hold = rank.Score(CombatTactic.Hold);
c.QuietSearchBonus = 15; c.KnownDistance = 90;
CombatUtilityScores.Hidden(rank,c,.5,0,false);
Check(Math.Abs(rank.Score(CombatTactic.Search)-search-15)<.00001);
Check(Math.Abs(rank.Score(CombatTactic.Hold)-hold+35)<.00001);
Check(rank.Score(CombatTactic.Grenade)==0);
c.GrenadeReady=true; c.Grenades=2;
CombatUtilityScores.Hidden(rank,c,.5,0,true);
Check(rank.Score(CombatTactic.Grenade)>5);
Check(rank.Score(CombatTactic.Hold)<0);
CombatUtilityScores.Visible(rank,c,.5);
Check(rank.Count==3);
var distantCover = rank.Score(CombatTactic.Cover);
c.CoverDistance=1;c.CoverReachable=true; c.RecentHit=true;
CombatUtilityScores.Visible(rank,c,.5);
Check(rank.Score(CombatTactic.Cover)>distantCover);
// Keep the opponent, health, ammunition and preset identical in both positions.
// The ranking used by the bot must change its first choice, not just its score.
var exposedContact = new CombatContact { Health=.65, Ammo=.8, EnemyDistance=23,
    IdealRange=25, CoverReachable=true, CoverDistance=1, Looking=true, RecentHit=true,
    CurrentExposure=.85 };
var defaultWeights = new SAIN.Preset.Shared.GlobalSettings.Categories.General.GeneralSettings();
CombatUtilityScores.Visible(rank,exposedContact,.5);
rank.ApplySettings(defaultWeights,true);
Check(rank[0] == CombatTactic.Cover);
exposedContact.CoverDistance=16;
CombatUtilityScores.Visible(rank,exposedContact,.5);
rank.ApplySettings(defaultWeights,true);
Check(rank[0] == CombatTactic.Shoot);
rank.Clear(); rank.Add(CombatTactic.Hold,8.001); rank.Add(CombatTactic.Push,8.002); rank.Add(CombatTactic.Search,8.0001);
rank.Sort(); Check(rank[0]==CombatTactic.Push && rank[1]==CombatTactic.Hold);
rank.Retain(CombatTactic.Hold,.0001); Check(rank[0]==CombatTactic.Push);
rank.Retain(CombatTactic.Hold,1); Check(rank[0]==CombatTactic.Hold);
var tracker = new CombatPlanProgress();
void Step(float t,float x,bool arrived=false,string pause="",bool move=true,bool firing=false) =>
    tracker.Observe(t,x,0,0,true,move,!move,arrived,firing,pause);
Step(0,1);Step(.25f,1);
Check(tracker.Current.State=="tracking" && tracker.Current.StalledSeconds==.25f);
Step(.5f,1.3f);Check(tracker.Current.StalledSeconds==0 && tracker.Current.ProgressMeters>.29f);
Step(.75f,1.3f,false,"hands");Check(tracker.Current.State=="paused" && tracker.Current.MovementSeconds==.5f);
Step(1,1.3f,true);Check(tracker.Current.State=="arrived" && tracker.Current.HoldSeconds==0);
Step(1.25f,1.3f,true);Check(tracker.Current.HoldSeconds==.25f);
Step(1.5f,1.3f,false,"shooting",false,true);Check(tracker.Current.Productive && tracker.Current.HoldSeconds==0);
Step(5,1.3f);Check(tracker.Current.MovementSeconds==.5f);
Step(2,1.3f);Check(tracker.Current.MovementSeconds==0);
Console.WriteLine($"{checks} tactical decision checks passed.");

var boss = EnemyIdentity.Identify("bossKilla");
var guard = EnemyIdentity.Identify("followerBully");
Check(boss.ExpectsGroup && guard.ExpectsGroup && !EnemyIdentity.Identify("pmcUSEC").ExpectsGroup);
var early = new EnemyRoleAssessment(boss, default, .1, 0, 0);
var late = new EnemyRoleAssessment(boss, default, .95, 0, 0);
Check(early.Caution(.5)>late.Caution(.5));
Check(new EnemyRoleAssessment(default,guard,.1,0,2).Caution(.5)<early.Caution(.5));
Check(new EnemyRoleAssessment(default,default,.1,3,2).Caution(.5)==0);
var sighting = new EscortSighting();
var lastGuard = new System.Numerics.Vector3(12, 4, 8);
sighting.Observe(guard, lastGuard, 10);
sighting.Observe(EnemyIdentity.Identify("assault"), lastGuard, 18);
sighting.Observe(boss, lastGuard + new System.Numerics.Vector3(100, 0, 0), 5);
sighting.Observe(boss, new System.Numerics.Vector3(float.NaN, 0, 0), 19);
sighting.Observe(boss, lastGuard, float.PositiveInfinity);
Check(sighting.Near(lastGuard, 25).Role == ContactRole.Guard);
Check(sighting.Near(lastGuard + new System.Numerics.Vector3(35,0,0), 40).Role == ContactRole.Guard);
Check(!sighting.Near(lastGuard + new System.Numerics.Vector3(35.1f,0,0), 25).ExpectsGroup);
Check(!sighting.Near(lastGuard, 40.1f).ExpectsGroup && !sighting.Near(lastGuard, 9.9f).ExpectsGroup);
sighting = default;
Check(!sighting.Near(lastGuard, 10).ExpectsGroup);
Console.WriteLine($"{checks} tactical decision checks including escorts passed.");

var w = new HiddenCombatMovement();
var origin=System.Numerics.Vector3.Zero;
bool Walk(float now,ECombatDecision decision,float distance=10,bool fallback=false,bool cover=false) =>
    w.Observe(now,origin,decision,fallback,cover,distance);
Check(!Walk(1,ECombatDecision.Search));Check(!Walk(6.9f,ECombatDecision.RushEnemy));
Check(Walk(7,ECombatDecision.RushEnemy));Check(w.MoveBanUntil==19 && w.FallBackBanUntil==22);
w.Reset();Check(w.MoveBanUntil==0 && w.FallBackBanUntil==0);
Check(!Walk(1,ECombatDecision.Search,1));Check(Walk(3,ECombatDecision.Search,1));
w.Reset();Check(!Walk(1,ECombatDecision.SeekCover,10,true));Check(!Walk(6,ECombatDecision.SeekCover,10,true));
Check(w.MoveBanUntil==0 && w.FallBackBanUntil==21);
w.Reset();Check(!Walk(1,ECombatDecision.Search));Check(!Walk(5,ECombatDecision.Freeze));Check(!Walk(8,ECombatDecision.Search));
w.Reset();
Check(!Walk(1,ECombatDecision.Search));
Check(!w.Observe(6, new(.5f,0,0), ECombatDecision.Search,false,false,10));
Check(w.Observe(7, new(.5f,0,0), ECombatDecision.Search,false,false,10));
w.Reset();
Check(!Walk(1,ECombatDecision.Search));
Check(!w.Observe(6, new(.501f,0,0), ECombatDecision.Search,false,false,10));
Check(!w.Observe(7, new(.501f,0,0), ECombatDecision.Search,false,false,10));
w.Reset(); // Same production reset called when control passes to ghost mode.
Check(!Walk(90,ECombatDecision.Search) && w.MoveBanUntil==0 && w.FallBackBanUntil==0);
Check(!Walk(95.99f,ECombatDecision.Search) && Walk(96,ECombatDecision.Search));
var weights = new SAIN.Preset.Shared.GlobalSettings.Categories.General.GeneralSettings{HiddenPushWeight=0,HiddenSearchWeight=2};
rank.Clear();rank.Add(CombatTactic.Hold,11);rank.Add(CombatTactic.Search,6);rank.Add(CombatTactic.Push,100);
rank.ApplySettings(weights,false);Check(rank.Count==2 && rank[0]==CombatTactic.Search && rank.Score(CombatTactic.Search)==12);
rank.Clear();rank.Add(CombatTactic.Push,28);rank.ApplySettings(weights,true);Check(rank.Count==1 && rank.Score(CombatTactic.Push)==28);
Console.WriteLine($"{checks} tactical decision checks including stalls and weights passed.");
CombatScoreCase.VerifyReference(Path.Combine(AppContext.BaseDirectory, "comet-scores.tsv"));
ChoiceVariationCases.Run();
LoadoutCases.Run();
FearCases.Run();
EncounterCases.Run();
ThreatCases.Run();

SelfActionAndAssaultCases.Run();
PersonalContactCases.Run();
