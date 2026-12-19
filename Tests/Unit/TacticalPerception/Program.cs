using Newtonsoft.Json;
using SAIN.Classes.Bot.Sense.Hearing;
using SAIN.Preset.Shared.GlobalSettings.Categories;
using SAIN.Preset.Shared.GlobalSettings.Categories.Look.VisionSpeed;
using SAIN.SAINComponent.Classes;
using SAIN.SAINComponent.Classes.EnemyClasses;

int checks = 0;
void Expect(bool passes, string context)
{
    checks++;
    if (!passes) throw new Exception(context);
}
void Equal(float actual, float expected, string context) =>
    Expect(Math.Abs(actual - expected) < .0001f, $"{context}: {actual} instead of {expected}");

var floors = JsonConvert.DeserializeObject<HearingSettings>("{}").FloorHearing;
var close = JsonConvert.DeserializeObject<VisionSpeedSettings>("{}").CloseDetection;
float Range(float h, bool shot = false, float distance = 20, float env = .5f, float occ = .75f) =>
    TacticalPerception.HearingRange(floors, 60f, distance, h, env, occ, shot);
float Sight(float native, float distance, float third = 2, float unknown = 1.5f) =>
    TacticalPerception.SightModifier(close, native, distance, third, unknown);

foreach (var (h, noise, shot) in new[] {
    (2.499f, 60f, 60f), (2.5f, 30f, 60f), (5.499f, 30f, 60f), (5.5f, 18f, 51f) })
{
    Equal(Range(h), noise, $"other sound {h}");
    Equal(Range(h, true), shot, $"gunshot {h}");
}
Equal(Range(6, distance: 61), 60, "already outside native range");
Equal(Range(6, env: 0), 60, "invalid environment");
Equal(Range(6, occ: 1.01f), 60, "unexpected boosted occlusion");
Equal(Range(float.NaN), 60, "missing source height");
floors.Enabled = false;
Equal(Range(6), 60, "disabled floor adjustment");
foreach(float height in new[]{2.499f,2.5f,2.501f,5.499f,5.5f,5.501f})
    Equal(Range(height),60,"disabled at the height-band boundaries");
Equal(Sight(6, 6), 6, "start is exclusive");
Equal(Sight(6, 3), 2, "cap does not apply at full-distance boundary");
Equal(Sight(6, 2.99f), 1, "cap inside full distance");
// The close-range setting caps situational factors relative to the bot's own
// base acquisition time. Crossing 3 m must not switch off the PMC rate itself.
float InitialPmc(float modifier) => InitialSight.AdjustDelay(modifier, true, false, false);
Equal(InitialPmc(Sight(6, 2.99f)), InitialPmc(1), "close cap respects the unaware PMC baseline");
Equal(InitialPmc(Sight(6, 3)), 2 * InitialPmc(1), "distraction removed at the cap boundary");
Equal(InitialPmc(Sight(1, 2.99f, 1, 1)), InitialPmc(Sight(1, 3, 1, 1)), "stable baseline across the cap");
Equal(InitialSight.AdjustDelay(Sight(6, 2.99f), true, false, true), 1, "alerted PMC close cap");
Equal(Sight(.3f, 2), .1f, "a fast native acquisition stays fast");
Equal(Sight(.5f, 5, .5f, .5f), 2, "remove both factors even when below one");
Equal(Sight(2, 1, float.NaN), 2, "invalid distraction");
close.ReductionPercent = 50;
Equal(Sight(5, 2), 3, "partial adjustment");
close.ReductionPercent = 0;
Equal(Sight(5, 2), 5, "no adjustment");
close.Enabled = false;
close.ReductionPercent = 100;
Equal(Sight(5, 2), 5, "disabled sight adjustment");
foreach(float distance in new[]{2.999f,3,3.001f,5.999f,6,6.001f})
    Equal(Sight(5,distance),5,"disabled acquisition at each distance boundary");
var custom = JsonConvert.DeserializeObject<FloorHearingSettings>(
    """{"Enabled":false,"MinimumHeight":4,"OneFloorOther":0.25,"SeveralFloorsOther":1,"OneFloorGunfire":0.65,"SeveralFloorsGunfire":0.3}""");
var saved = JsonConvert.DeserializeObject<FloorHearingSettings>(JsonConvert.SerializeObject(custom));
Expect(!saved.Enabled && saved.MinimumHeight == 4 && saved.OneFloorOther == .25f && saved.SeveralFloorsOther == .25f
    && saved.OneFloorGunfire == .65f && saved.SeveralFloorsGunfire == .3f, "custom floor settings survive serialization");
var imported = JsonConvert.DeserializeObject<CloseDetectionSettings>(
    """{"Enabled":false,"StartDistance":2,"FullDistance":5,"ReductionPercent":42}""");
Expect(!imported.Enabled && imported.StartDistance == 2 && imported.FullDistance == 1.9f
    && imported.ReductionPercent == 42, "custom sight settings and dependent bounds");
Console.WriteLine($"{checks} tactical perception checks passed.");
var hearing = new HearingSettings();
var gunfire = new DistantGunfireReaction();
GunfireResponse Hear(float at, float distance = 130, bool busy = false, bool chase = true,
    bool canLook = true, float hit = 0) =>
    gunfire.Decide(hearing, at, at, distance, 80, 0, hit, busy, chase, canLook);
Expect(Hear(100) == GunfireResponse.Search, "first eligible search");
Expect(Hear(101) == GunfireResponse.Glance, "independent glance during search cooldown");
Expect(Hear(108.9f) == GunfireResponse.Ignore && Hear(109) == GunfireResponse.Glance, "glance interval");
Expect(Hear(120, canLook:false) == GunfireResponse.Ignore, "sprinting");
Expect(Hear(125, busy:true) == GunfireResponse.Ignore, "other contact");
Expect(Hear(126, distance:400, busy:true, hit:124) == GunfireResponse.Search, "incoming priority");
Expect(Hear(130, distance:251) == GunfireResponse.Ignore, "outside interest");
Expect(Hear(140, distance:80, busy:true) == GunfireResponse.Search, "personal near boundary");
Expect(Hear(160) == GunfireResponse.Search, "search cooldown expires");
hearing.AllowDistantGunfireSearch = false;
Expect(Hear(230) == GunfireResponse.Glance, "search disabled");
Expect(Hear(237.999f)==GunfireResponse.Ignore && Hear(238)==GunfireResponse.Glance &&
    Hear(290)==GunfireResponse.Glance, "with search disabled the eight second glance survives the search deadline");
Console.WriteLine($"{checks} total perception checks including distant gunfire passed.");

int previousChecks = checks;
var movement = JsonConvert.DeserializeObject<HearingSettings>("{}").MovementSounds;
Expect(movement.Enabled && movement.Footsteps && movement.JumpsAndLandings && movement.GaitBasedRange, "older preset enables movement hearing defaults");
float Gait(bool sprint = false, bool crouch = false, bool covert = false, float v = 1) =>
    FootstepAudibility.Range(movement, sprint, crouch, covert, v, 1f);
Equal(Gait(), 20, "walk");
Equal(Gait(v: 0), 20, "animation transition");
Equal(Gait(v: .25f), 5, "quiet at quarter speed");
Equal(Gait(v: .251f), 20, "walking above quarter speed");
Equal(Gait(crouch: true), 5, "crouched");
Equal(Gait(covert: true), 5, "covert");
Equal(Gait(sprint: true, crouch: true), 30, "sprint wins");
Equal(FootstepAudibility.Listener(false, true, true, true, true), .6f*.8f*.8f*.85f*.65f, "combined listener modifiers");
Equal(FootstepAudibility.Environment(true, true, true), .14f, "different bunker");
Equal(FootstepAudibility.Environment(true, false, true), .462f, "depth in same bunker");
Equal(FootstepAudibility.Chance(.25f, 20, false), 1f, "guaranteed near barefoot ear");
Equal(FootstepAudibility.Chance(20.01f, 20, true), 0f, "outside effective range");
Equal(FootstepAudibility.Chance(8, 20, true), 1f-7f/69f, "one-roll headset falloff");
Equal(FootstepAudibility.Chance(91, 91, false), .01f, "minimum at range");
Equal(FootstepAudibility.Chance(float.NaN, 20, true), 0f, "invalid distance");
var stamp = new MovementSoundStamp();
Expect(stamp.Accept(10, false, .2f) && stamp.Accept(10.03f, false, .2f), "native repeats preserved");
Expect(!stamp.Accept(10.1f, true, .2f), "native and observed step deduplicated");
Expect(stamp.Accept(10.23f, true, .2f) && !stamp.Accept(10.25f, false, .2f), "opposite ordering deduplicated");
Expect(stamp.Accept(10.43f, true, .2f), "interval boundary");
var adjusted = JsonConvert.DeserializeObject<MovementHearingSettings>("{\"GaitBasedRange\":false,\"QuietRangeMeters\":100,\"WalkRangeMeters\":1,\"SprintRangeMeters\":1}");
Expect(!adjusted.GaitBasedRange && adjusted.QuietRangeMeters < adjusted.WalkRangeMeters && adjusted.WalkRangeMeters < adjusted.SprintRangeMeters,
    "native mode and increasing custom bounds");
Console.WriteLine($"{checks-previousChecks} movement playback and gait checks passed.");
