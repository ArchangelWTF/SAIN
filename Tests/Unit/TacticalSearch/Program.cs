using System.Numerics;
using SAIN.Classes.Bot.Search;
using SAIN.Preset.Shared.GlobalSettings.Categories.General;
using SAIN.Preset.Shared.Models.Preset.Personalities;

var settings = new TacticalSearchSettings();
int count = 0, rolls = 0;
var episode = new SearchEpisode();
int starts = 0;
foreach (double t in new[] {654.4,662.8,670.4,680.0,684.2,685.2,686.3,687.4,687.8,688.9,689.9,691.0,692.0,695.2,698.4,722.7,731.0,739.0})
    if (episode.Enter("target",t)) starts++;
Check(starts == 2, "Streets search pulses must not restart the same approach");
Check(episode.Enter("other",740), "A different contact starts a new search");
episode.Finish("other");
Check(episode.Enter("other",741), "A completed search can be repeated");
void Check(bool ok, string description)
{
    if (!ok) throw new Exception(description);
    count++;
}

Check(TacticalContactWatch.DistantHold(210, 40, 25) && !TacticalContactWatch.DistantHold(210, 39, 25)
    && !TacticalContactWatch.DistantHold(210, 40, 24), "release only a stale and stationary distant contact");
Check(TacticalContactWatch.DistantHold(210, 95, 55), "Customs distant idle scav releases the contact");
Check(!TacticalContactWatch.DistantHold(20, 200, 200) && !TacticalContactWatch.DistantHold(210, 2, 55) &&
      !TacticalContactWatch.DistantHold(210, 95, 1), "nearby, fresh or moving contacts are preserved");
var quiet = new TacticalSearchRules();
object target = new(), replacement = new();
bool Approach(object e, float now, float distance, out float speed, out float pose,
    float seen = 100, float fire = 100, bool loot = false, float chance = .5f) =>
    quiet.TryQuiet(settings, e, now, distance, seen, fire, chance, loot, () => { ++rolls; return .3f; }, out speed, out pose);
Check(!Approach(target, 0, 40, out _, out _) && rolls == 0, "outside route range");
Check(!Approach(target, 0, 9, out _, out _, seen: 1) && rolls == 0, "recent visual");
Check(!Approach(target, 0, 9, out _, out _, fire: 4) && rolls == 0, "incoming fire");
Check(Approach(target, 1, 21, out var speed, out var pose) && speed == .7f && pose == 1, "walk");
Check(Approach(target, 2, 12, out speed, out pose) && speed == .45f && pose == .6f && rolls == 1, "crouch, same draw");
Check(Approach(target, 21, 12, out _, out _) && !Approach(target, 21.1f, 12, out speed, out pose)
      && speed == 1 && pose == 1 && rolls == 1, "release after budget");
Check(!Approach(replacement, 22, 12, out _, out _, chance:.15f) && rolls == 2, "fresh encounter");
Check(Approach(replacement, 55, 12, out _, out _, chance:0, loot:true) && rolls == 3, "new draw after silence; looting");
quiet.Reset();
Check(Approach(replacement, 56, 1, out _, out _) && rolls == 4, "reset on lost authority");

bool Heard(float silence=15, bool seen=false, bool visited=false, bool audio=false, float delay=15,
    bool own=true, bool searches=true, bool enabled=true) =>
    TacticalSearchRules.HeardWentQuiet(own, seen, visited, silence, searches, audio, delay, enabled);
Check(Heard() && Heard(audio:true,delay:15.01f), "silence and slow audio");
Check(!Heard(14.99f) && !Heard(float.NaN) && !Heard(audio:true), "silence and native boundaries");
Check(!Heard(seen:true) && !Heard(visited:true) && !Heard(own:false) &&
      !Heard(searches:false) && !Heard(enabled:false), "source, arrival, scope and personality");

var watch = new TacticalContactWatch();
string reason(bool visible, bool visited, float silence, float duration) =>
    TacticalContactWatch.ForgetReason(visible, visited, silence, settings.ForgetAfterSilence, duration);
Check(reason(false,true,20,0) == "search-check-position-empty" && reason(false,true,19.9f,45) == null, "visited, new evidence");
Check(reason(true,true,80,50) == null && reason(false,false,80,44.9f) == null &&
      reason(false,false,80,45) == "search-stalled-before-first-move", "stalled boundaries");
float Observe(object e, float now, float stamp = 0, int x = 0, int dest = 3, bool idle = true) =>
    watch.Observe(e, now, stamp, new Vector3(x,0,0), new Vector3(dest,0,0), 1f, idle);
for (int i=0;i<=45;i++) Check(Observe(target,i) == i, "continuous clock " + i);
Check(Observe(target,46, 1) == 0 && Observe(target,47,1) == 1, "new clue");
Check(Observe(target,48,1,1) == 0 && Observe(target,49,1,1,4) == 0, "position and destination");
Check(Observe(replacement,50,1,1,4) == 0 && Observe(replacement,55,1,1,4) == 0, "subject and tick gap");
Check(Observe(replacement,56,1,1,4,false) == 0 && Observe(replacement,57,1,1,4) == 0, "movement resumed");
// A newer sound at the same position is still new evidence. It must restart
// the unstarted-search clock as well as the separate visited-place timeout.
watch.Clear();
string CheckUnstarted(float now, float soundTime) =>
    reason(false, false, now - soundTime, Observe(target, now, soundTime));
for (int tick = 0; tick <= 44; tick++)
    Check(CheckUnstarted(tick, 0) == null, "unstarted before its deadline");
Check(CheckUnstarted(45, 45) == null, "new sound on the deadline");
for (int tick = 46; tick < 90; tick++)
    Check(CheckUnstarted(tick, 45) == null, "previous idle time cannot carry into the new search");
Check(CheckUnstarted(90, 45) == "search-stalled-before-first-move", "new search remained idle for 45 seconds");
Check(reason(false, true, 0, 45) == null && reason(true, true, 20, 45) == null,
    "fresh sound and visible target suppress release even if the previous clock was complete");
Check(TacticalSearchRules.DefaultChance(EPersonality.Wreckless) == .15f &&
      TacticalSearchRules.DefaultChance(EPersonality.Coward) == .9f, "personality chance boundaries");
Console.WriteLine($"{count} tactical search checks passed.");
