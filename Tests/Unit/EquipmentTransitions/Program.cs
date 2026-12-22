using SAIN.SAINComponent.Classes;
using SAIN.SAINComponent.Classes.WeaponFunction;
using SAIN.SAINComponent.Classes.Info;
using SAIN.Preset.Shared.Enums;

static void Require(bool ok, string description)
{
    if (!ok) throw new Exception(description);
}

Require(EmergencyReloadChoice.HasPressure(true,false,false,-1,999), "Incoming pressure");
Require(!EmergencyReloadChoice.HasPressure(false,false,true,10,3f), "Stale contact");
Require(!EmergencyReloadChoice.HasPressure(false,true,true,35,0), "Distant contact");
Require(EmergencyReloadChoice.NeedsReplacement(true,9,30,10), "Usable gain at threshold");
Require(!EmergencyReloadChoice.NeedsReplacement(true,10,30,30), "Do not discard a loaded magazine");
Require(!EmergencyReloadChoice.NeedsReplacement(true,8,30,8), "A spare must improve supply");
var queue = new MagazineRecovery<object>();
var original = new object();
Require(queue.Remember("a",original) && !queue.Remember("a",new object()), "Duplicate drop");
Require(queue.Remember("b",new object()) && ReferenceEquals(queue.Item,original), "Preserve first actual item");
queue.Finish();
Require(queue.Count == 1 && queue.Id == "b", "Advance on completed transaction");
queue.Clear();
Require(queue.Item == null && queue.Id == "", "Dispose discards pending items");
foreach (EWeaponClass category in Enum.GetValues<EWeaponClass>())
{
    float expected = category == EWeaponClass.marksmanRifle ? 2f : category == EWeaponClass.sniperRifle ? 3f : 1f;
    Require(RecoilDecay.RecoveryMultiplier(category, 2f, 3f) == expected, $"Unexpected recovery for {category}");
}
foreach (float multiplier in new[] { 1f, 2f, 3f })
{
    var (a, b) = (-2f, 3f);
    var (c, d) = (a, b);
    for (int i = 0; i < 10; i++)
        RecoilDecay.Advance(ref a, ref b, .02, .02f, .3f, multiplier, out _);
    RecoilDecay.Advance(ref c, ref d, .2, .02f, .3f, multiplier, out bool done);
    Require(!done && Math.Abs(a-c) < .00001 && Math.Abs(b-d) < .00001, "Tick partition changed the result");
    Require(a < 0 && b > 0 && Math.Abs(a) < 2 && b < 3, "Signed decay");
    RecoilDecay.Advance(ref a, ref b, 0, .02f, .3f, multiplier, out done);
    Require(!done && Math.Abs(a-c) < .00001, "Duplicate timestamp");
}
float h = -2f, v = -3f;
RecoilDecay.Advance(ref h, ref v, .01, .02f, .3f, 1, out bool ended);
Require(!ended && h < 0 && v < 0, "Negative angles are still active");
RecoilDecay.Advance(ref h, ref v, 600, .02f, .3f, 1, out ended);
Require(ended && h == 0 && v == 0, "Finish at rest");

// 4.5.1 dropped one quadrant of shots. Its mean absolute kick per axis
// was 3/4 * mean(1/3, 1) = 1/2 of the peak. Preserve that scale without
// cancelling either axis depending on the sign of the other.
foreach (float peak in new[] { 0f, .5f, 1f, 2.5f })
{
    Require(RecoilImpulse.Sample(peak, 0) == -peak && RecoilImpulse.Sample(peak, 1) == peak, "Signed recoil limits");
    Require(RecoilImpulse.Sample(peak, .5f) == 0, "Centered roll");
    float total = 0;
    for (int i = 0; i < 1024; ++i)
    {
        float roll = (i + .5f) / 1024;
        float kick = RecoilImpulse.Sample(peak, roll);
        Require(kick == -RecoilImpulse.Sample(peak, 1 - roll), "Recoil has a directional bias");
        Require(Math.Abs(kick) <= peak, "Recoil exceeds the weapon peak");
        total += Math.Abs(kick);
    }
    Require(Math.Abs(total / 1024 - peak / 2) < .00001f, "Unexpected mean recoil magnitude");
}
foreach (int rpm in new[] { 600, 800, 900 })
foreach (float rollH in new[] { .45f, .55f })
foreach (float rollV in new[] { .4f, .6f })
{
    float initialH = RecoilImpulse.Sample(2f, rollH), initialV = RecoilImpulse.Sample(2f, rollV);
    Require(Math.Abs(initialH) < 2f / 3 && Math.Abs(initialV) < 2f / 3, "Small kicks must be possible on both axes");
    float x = initialH, y = initialV;
    RecoilDecay.Advance(ref x, ref y, 60d / rpm, 1f / 60, .3f, 1f, out bool recovered);
    Require(!recovered && x * initialH > 0 && y * initialV > 0, $"Lost signed recoil between shots at {rpm} RPM");
    Require(Math.Abs(x) < Math.Abs(initialH) && Math.Abs(y) < Math.Abs(initialV), "No recovery between shots");
}

foreach (int hz in new[] { 30, 40, 60, 120, 144, 240 })
{
    float horizontal = -2f, vertical = 3f, onceH = horizontal, onceV = vertical;
    RecoilDecay.Advance(ref onceH, ref onceV, 1, 1f / 60f, .3f, 1f, out _);
    for (int frame = 0; frame < hz; frame++)
        RecoilDecay.Advance(ref horizontal, ref vertical, 1.0 / hz, 1f / 60f, .3f, 1f, out _);
    Require(Math.Abs(horizontal-onceH) < .00002f && Math.Abs(vertical-onceV) < .00002f, $"One second at {hz} FPS");
}
var stuck = new MagazineProgress();
object operation = new(), mag = new();
for (int i = 0; i <= 50; i++)
    Require(stuck.Stalled(i,operation,mag,i < 10 ? 1 : 2,0) == (i == 34), "Only one request after uninterrupted lack of progress");
Require(!stuck.Stalled(100,operation,mag,2,0) && !stuck.Stalled(101,null,null,0,0), "No recovery across sleep or an idle operation");
var watch = new ReloadWatchdog();
Require(!watch.IsStale(0,true,false,6) && !watch.IsStale(5.99,true,false,6), "Flag before timeout");
Require(!watch.IsStale(6,true,true,6) && !watch.IsStale(9,true,true,6), "Native reload still active");
Require(watch.IsStale(9.1,true,false,6), "Stale flag after operation");
Require(!watch.IsStale(10,false,false,6) && !watch.IsStale(11,true,false,6), "New flag starts a new timer");
Require(!watch.IsStale(5,true,false,6) && !watch.IsStale(10.9,true,false,6), "Clock reset");
Require(!watch.IsStale(double.NaN,true,false,6), "Invalid clock");
object scavRifle = new(), replacement = new();
for (int tick = 0; tick < 6; tick++)
    Require(!watch.IsStale(tick,true,false,6,scavRifle), "Scav reload grace");
Require(!watch.IsStale(6,true,true,6,scavRifle), "Real Scav reload resets the idle timer");
for (int tick = 7; tick < 13; tick++)
    Require(!watch.IsStale(tick,true,false,6,scavRifle), "Full idle window after native reload");
Require(!watch.IsStale(13,true,false,6,replacement), "Switching rifles resets the idle timer");
Require(!watch.IsStale(25,true,false,6,replacement), "Time asleep is not idle observation");
for (int tick = 26; tick <= 31; tick++)
    Require(watch.IsStale(tick,true,false,6,replacement) == (tick == 31), "Only the same idle Scav rifle can clear a stale reload");
int reloadCases = 0;
RifleReloadCases.Run(Require);
ReloadGainCases.Run((result,label) => { Require(result,label); reloadCases++; });
int supplyCases = 0;
Require(OutdoorWeaponRange.PreferLong(0,80,false,true),"Fresh distant contact");
Require(!OutdoorWeaponRange.PreferLong(0,79.9f,false,true),"Entry distance");
Require(!OutdoorWeaponRange.PreferLong(2,100,false,true),"Expired visual contact");
Require(!OutdoorWeaponRange.PreferLong(-1,100,false,true),"Hearing alone cannot start a distant switch");
Require(!OutdoorWeaponRange.PreferLong(0,100,true,true),"Close pressure");
Require(!OutdoorWeaponRange.PreferLong(0,100,false,false),"Scope or ammunition missing");
Require(!OutdoorWeaponRange.PreferMain(1,45,false,true),"Retain between entry and return");
Require(OutdoorWeaponRange.PreferMain(1,44,false,true),"Return on close known contact");
Require(!OutdoorWeaponRange.PreferMain(21,80,true,true),"Another recent distant contact retains the weapon");
Require(OutdoorWeaponRange.PreferMain(21,80,false,true),"Return after all contacts expire");
Require(OutdoorWeaponRange.PreferMain(0,80,true,false),"Return when the long weapon is empty");
Console.WriteLine("11 outdoor weapon range decisions passed.");
IndoorSupplyCases.Run((result,label) => { Require(result,label); supplyCases++; });
Console.WriteLine($"{supplyCases} indoor rifle supply checks passed.");
Console.WriteLine($"Recoil timing, reload watchdog, {reloadCases} magazine gain and {OpeningShotTests.Run()} opening shot checks passed.");

for (int sample = 1; sample <= 1000; sample++)
{
    float offset = sample / 100f;
    Require(Math.Abs(MarksmanRules.OpeningError(offset, true) - offset / 10f) < .00001f, "Prepared opening reduces aim error");
    Require(MarksmanRules.OpeningError(offset, false) == offset, "Normal aiming unchanged after the opening");
}
for (int flags = 0; flags < 16; flags++)
    Require(MarksmanRules.Unseen((flags&1)!=0, (flags&2)!=0, (flags&4)!=0, (flags&8)!=0) == (flags==0), "Reciprocal awareness");
Require(!MarksmanRules.PreferHead(0, false) && MarksmanRules.PreferHead(.849f, true) &&
    !MarksmanRules.PreferHead(.85f, true), "Exposed part and per-attempt preference");
Require(MarksmanRules.OutOfRange(true, true, "shotgun", 191) && !MarksmanRules.OutOfRange(false, true, "shotgun", 191)
    && !MarksmanRules.OutOfRange(true, false, "shotgun", 191) && !MarksmanRules.OutOfRange(true, true, "shotgun", 79)
    && !MarksmanRules.OutOfRange(true, true, "assaultRifle", 191), "Streets post and ordinary contacts");
Require(MarksmanRules.BetterSlot("assaultRifle", true, 1) && !MarksmanRules.BetterSlot("assaultRifle", false, 1)
    && !MarksmanRules.BetterSlot("assaultRifle", true, 0) && !MarksmanRules.BetterSlot("shotgun", true, 5), "W05 alternate");
float deferStart = -1;
Require(!MarksmanRules.Defer(ref deferStart, 7, true, false, false) &&
    !MarksmanRules.Defer(ref deferStart, 10, true, false, true) &&
    !MarksmanRules.Defer(ref deferStart, 13, true, false, false) &&
    MarksmanRules.Defer(ref deferStart, 18, true, false, false) &&
    !MarksmanRules.Defer(ref deferStart, 19, true, true, false) &&
    !MarksmanRules.Defer(ref deferStart, 20, false, false, false) && deferStart < 0, "Busy and danger interrupt post handoff");
Console.WriteLine("Marksman awareness, aim preference, equipment and handoff passed.");

Require(MarksmanRules.BelowPost(5, 9) && !MarksmanRules.BelowPost(3, 9) &&
    !MarksmanRules.BelowPost(10, 400), "Post requires elevation and horizontal proximity");
Require(!MarksmanRules.ClearsBase(-12, 0, 12, 0, 10) && MarksmanRules.ClearsBase(-12, 10, 12, 10, 10)
    && MarksmanRules.ClearsBase(0, 0, -14, 0, 0) && !MarksmanRules.ClearsBase(1, 2, 1, 2, 3),
    "NavMesh shortcuts, tangent path, leaving the base and duplicate corners");
Console.WriteLine("Elevated contact and route clearance passed.");
