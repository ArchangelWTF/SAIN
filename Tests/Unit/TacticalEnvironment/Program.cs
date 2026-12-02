using SAIN.SAINComponent.Classes.Memory;
using SAIN.Preset.Shared.GlobalSettings.Categories.General;

var c = new TacticalEnvironmentSettings();
int n = 0;
void Check(bool ok, string why)
{
    n++;
    if (!ok) throw new Exception(why);
}
var cache = new EnvironmentContext();
Check(
    cache.NeedsSample(10, 0, 0, 0, c) && cache.NeedsCeiling(10, 0, 0, 0, c),
    "new bot needs observations"
);
foreach (var ai in new bool?[] { null, false, true })
foreach (var eft in new bool?[] { null, false, true })
{
    cache.Clear();
    cache.Observe(10, 0, 0, 0, ai, eft);
    var t = cache.Read(10, 0, 0, 0, c);
    string expected =
        ai == true && eft == false ? "conflicting"
        : ai == true || eft == true ? "indoor"
        : eft == false ? "outdoor"
        : "unknown";
    Check(
        t.Reported == expected && t.AiIndoorZone == ai && t.EftIndoor == eft,
        "source combination " + ai + "/" + eft
    );
    Check(
        t.Ceiling == "not-checked"
            && t.CeilingHeight == null
            && t.Influence == "observation-only",
        "native flags do not prove ceiling or safe cover"
    );
}
cache.Observe(10, 0, 0, 0, false, true);
Check(!cache.Read(10, 0, 0, 0, c).Conflict, "Factory absent zone is not contradictory");
Check(
    !cache.NeedsSample(10.49, .9, 0, 0, c) && cache.NeedsSample(10.5, 0, 0, 0, c),
    "time expiry boundary"
);
foreach (var p in new[] { (1d, 0d, 0d), (0d, 1d, 0d), (0d, 0d, 1d), (.6, .6, .6) })
    Check(
        cache.NeedsSample(10.1, p.Item1, p.Item2, p.Item3, c),
        "3D movement invalidation"
    );
foreach (var now in new[] { 9d, double.NaN, double.PositiveInfinity })
    Check(cache.NeedsSample(now, 0, 0, 0, c), "invalid or reversed time");
Check(
    cache.Read(10.1, 1, 0, 0, c).Reported == "unknown",
    "stale location never returned as current"
);
var consumerCache = new EnvironmentContext();
consumerCache.Observe(10, 0, 0, 0, false, false);
Check(
    consumerCache.Read(10.5, 0, 0, 0, c).Reported == "unknown",
    "expired outdoor context reproduces tactic rejection"
);
if (consumerCache.NeedsSample(10.5, 0, 0, 0, c))
    consumerCache.Observe(10.5, 0, 0, 0, false, false);
Check(
    consumerCache.Read(10.5, 0, 0, 0, c).Reported == "outdoor"
        && !consumerCache.NeedsSample(10.5, 0, 0, 0, c),
    "consumer refresh restores native context once"
);
consumerCache.Observe(10.6, 2, 0, 0, true, true);
Check(
    consumerCache.Read(10.6, 2, 0, 0, c).Reported == "indoor",
    "actual doorway transition still invalidates outdoor tactic"
);
cache.ObserveCeiling(10, 0, 0, 0, c, new("detected", "overhead-surface", 3));
var hangar = cache.Read(10.1, 0, 0, 0, c);
Check(
    hangar.Ceiling == "detected"
        && hangar.CeilingHeight == 3
        && hangar.CeilingAge > 0
        && hangar.ValidFor < .5,
    "cached physical hit carries age"
);
cache.Observe(10.2, 0, 0, 0, false, false);
Check(
    cache.Read(10.2, 0, 0, 0, c).Reported == "outdoor"
        && cache.Read(10.2, 0, 0, 0, c).Ceiling == "detected",
    "canopy: physical roof does not force indoor"
);
Check(
    cache.Read(10.5, 0, 0, 0, c).Ceiling == "not-checked",
    "ceiling expires independently from refreshed flags"
);
Check(
    cache.Read(10.3, 2, 0, 0, c).Ceiling == "not-checked",
    "doorway movement invalidates ceiling"
);
cache.Observe(10.3, 2, 0, 0, false, false);
Check(
    cache.Read(10.3, 2, 0, 0, c).Ceiling == "not-checked",
    "refresh flags cannot resurrect old roof"
);
cache.ObserveCeiling(10.3, 2, 0, 0, c, new("clear-to-limit", "no-hit-within-limit"));
Check(
    cache.Read(10.4, 2, 0, 0, c).CheckedDistance == 20
        && cache.Read(10.4, 2, 0, 0, c).Ceiling == "clear-to-limit",
    "no-hit limit explicit"
);
Check(
    cache.NeedsCeiling(10.4, 2, 0, 0, new() { CeilingDistance = 30 }),
    "range change invalidates cache"
);
cache.ObserveCeiling(10.4, 2, 0, 0, c, new("deferred", "probe-budget-deferred"));
Check(
    cache.Read(10.4, 2, 0, 0, c).Ceiling == "deferred"
        && cache.NeedsCeiling(10.4, 2, 0, 0, c),
    "budget deferred not a cached negative"
);
cache.Observe(11, 2, 0, 0, false, false);
Check(cache.Read(11, 2, 0, 0, c).Ceiling == "not-checked", "deferred attempt also expires");
Check(
    cache.Read(11, 2, 0, 0, new() { Enabled = false }).ValidFor == 0,
    "disabled context empty"
);
cache.Clear();
Check(
    cache.Read(11, 2, 0, 0, c).ValidFor == 0 && cache.NeedsCeiling(11, 2, 0, 0, c),
    "raid/scope reset clears all observations"
);
Check(
    CeilingClassifier.Classify(false, false, false, 0, 0, 20).State == "clear-to-limit",
    "open ray is only clear to limit"
);
Check(
    CeilingClassifier.Classify(true, false, false, 0, 0, 20).State == "uncertain",
    "saturation cannot claim open sky"
);
Check(
    CeilingClassifier.Classify(false, true, true, 20, -.5, 20).State == "detected",
    "sloped ceiling boundary"
);
foreach (var v in new[] { 0d, -1, double.NaN, double.PositiveInfinity, 21 })
    Check(
        CeilingClassifier.Classify(false, true, true, v, -1, 20).State == "uncertain",
        "bad hit distance"
    );
foreach (var v in new[] { 0d, 1, double.NaN, double.PositiveInfinity, -.49 })
    Check(
        CeilingClassifier.Classify(false, true, true, 3, v, 20).State == "uncertain",
        "wall side or invalid normal"
    );
Check(
    CeilingClassifier.Classify(false, true, false, 3, -1, 20).State == "uncertain",
    "unconfirmed collider not safe structure"
);
var budget = new EnvironmentProbeBudget();
for (int i = 0; i < 4; i++)
    Check(budget.TryBegin(1), "bounded shared probe allocation");
Check(!budget.TryBegin(1) && budget.TryBegin(2), "all bots share quota; next frame resets");
budget.Charge(.25);
Check(!budget.TryBegin(2), "soft time cutoff before next query");
budget.Clear();
Check(budget.TryBegin(2), "lifecycle resets budget");
budget.Charge(double.NaN);
Check(!budget.TryBegin(2), "invalid timing fails closed");
var snapshot = hangar;
cache.Observe(12, 0, 0, 0, true, false);
Check(snapshot.Reported == "indoor", "published snapshot does not mutate with cache");
Console.WriteLine($"{n} tactical environment checks passed.");
