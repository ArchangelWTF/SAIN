using SAIN.Components;
using System.Text.Json;

static void Require(bool state,string message)
{
    if (!state) throw new Exception(message);
}
RetentionCases.Verify();
var display = new TacticalActionSample();
display.Observe("M06", "shot", 1f);
Require(display.Read(2f) == "SAIN:Action:Prefire:Shot fired", "A confirmed shot should cross two marker samples");
Require(display.Read(2.5f) == null, "A completed gesture persisted");
display.Observe("W03","requested internal-item-id",3f);
Require(display.Read(3f) == null, "A proposed change was shown as completed");
display.Observe("W03","ready internal-item-id",4f);
Require(display.Read(4f) == "SAIN:Action:Weapon switch:Primary ready", "A ready weapon must omit its private ID");
display.Clear();
Require(display.Read(4f) == null, "An old owner's gesture persisted");
var first=new BotComponent {ProfileId="one",GoalEnemy=new(){EnemyProfileId="target"}};
var other=new BotComponent {ProfileId="two"};
var entries=new List<TacticalRaidJournal.Entry>();
using var journal=new TacticalRaidJournal();
Require(!journal.Recording,"A dormant journal should do no work.");
using var measuredJournal = new TacticalRaidJournal();
long MeasureWrites(int n)
{
    long before = GC.GetAllocatedBytesForCurrentThread();
    for (int i = 0; i < n; ++i) measuredJournal.Record(first, "decision", "accepted", "probe");
    return GC.GetAllocatedBytesForCurrentThread() - before;
}
MeasureWrites(100);
long quietBytes = MeasureWrites(10000);
Require(quietBytes == 0 && measuredJournal.Count("one","probe","accepted")==0, "Quiet journal allocated or counted a dormant observation");
var logging = SAIN.SAINPlugin.LoadedPreset.GlobalSettings.General;
logging.WriteTacticalJournal = true;
logging.QuietLogging = true;
MeasureWrites(100);
long quietWithWriter = MeasureWrites(10000);
Require(quietWithWriter == 0 && !measuredJournal.Recording && measuredJournal.Count("one","probe","accepted")==0,
    "Quiet mode must skip action recording even with the raid journal enabled");
logging.QuietLogging = false;
logging.WriteTacticalJournal = false;
int delivered = 0;
void Count(TacticalRaidJournal.Entry e) { if (e.Actor == "one" && e.Target=="target") delivered++; }
measuredJournal.Observed += Count;
MeasureWrites(100);
long observedBytes = MeasureWrites(10000);
measuredJournal.Observed -= Count;
Require(delivered == 10100 && observedBytes == 0, "Steady subscribed journal allocated or lost events");
Console.WriteLine($"10000 journal calls after warmup: {quietBytes} bytes disabled, {quietWithWriter} quiet with writer enabled, {observedBytes} with one observer.");
journal.Record(first,"decision","considered","Cover");
Require(journal.Count("one","Cover","considered")==0,"A dormant journal incremented a counter.");
Action<TacticalRaidJournal.Entry> broken=_=>throw new Exception("consumer error");
journal.Observed+=broken;
journal.Observed+=entries.Add;
journal.Record(first,"decision","considered","Cover");
journal.Record(first,"decision","roll declined","Cover");
journal.Record(other,"decision","accepted","Cover");
journal.Record(first,"maneuver","started","S04");
journal.Record(first,"weapon","requested","old");
journal.Record(first,"weapon","in hands","new");
journal.Record(first,"weapon","ready","new");
journal.Record(other,"control","native","external",6f,"");
Require(entries.Count==8 && entries.Select(x=>x.Sequence).SequenceEqual(Enumerable.Range(1,8)),"Observer isolation and ordering");
Require(entries.All(x=>x.Raid==journal.Raid) && entries[0].Target=="target" && entries[7].Actor=="two" &&
    entries[7].Target=="" && entries[7].Value==6f,"Raid identity, actor, target and control duration");
Require(journal.Count("one","Cover","considered")==1 && journal.Count("one","Cover","roll declined")==1 &&
    journal.Count("one","Cover","accepted")==0 && journal.Count("two","Cover","accepted")==1 &&
    journal.Count("one","S04","started")==1,"Per actor, action and decision stage");
Require(entries.Skip(4).Take(3).Select(x=>x.Stage).SequenceEqual(new[]{"requested","in hands","ready"}),"Weapon lifecycle");
journal.Record(first,"combat","death");
Require(entries[^1].Target == null,"Unknown killer of a bot with a goal enemy");
journal.Record(first,"combat","death",target:"third-party");
Require(entries[^1].Target == "third-party","Known killer differs from the victim's goal enemy");
journal.Observed-=broken;
journal.Observed-=entries.Add;
Require(!journal.Recording,"Unsubscribing should disable a journal without a writer.");
VerbosityCases.Verify(first);
var draws = new List<string>();
foreach (var id in new[] { "A04", "A05", "A05" })
{
    int n = draws.Count + 1;
    var info = new { opportunity = n, roll = 0.1, selected = "Hold", options = new[] { new { decision = "Hold", probability = 1d } } };
    var sample = new TacticalRaidJournal.Entry(journal.Raid, n, n, "one", "target", "draw", "rolled", "Hold", 0, id, data: info);
    draws.Add(Newtonsoft.Json.JsonConvert.SerializeObject(sample));
    using var serialized = JsonDocument.Parse(draws.Last());
    var payload = serialized.RootElement.GetProperty("mixing");
    if (id == "A05") payload = payload.GetProperty("mistake");
    Require(payload.GetProperty("opportunity").GetInt32() == n && ReferenceEquals(sample.Data, info)
        && !serialized.RootElement.TryGetProperty("Data", out _), "One draw payload for disk and native observers");
}
if (args is ["--draws", var drawFile]) File.WriteAllLines(drawFile, draws);
var dir=Directory.CreateTempSubdirectory("sain-journal-");
try
{
    BepInEx.Paths.BepInExRootPath=dir.FullName;
    SAIN.SAINPlugin.LoadedPreset.GlobalSettings.General.WriteTacticalJournal=true;
    journal.UpdateLocation(null);
    journal.Record(first,"combat","shot",target:"manual-target",action:"Suppress");
    journal.UpdateLocation("factory4_day", "my-profile");
    journal.UpdateLocation("factory4_day");
    journal.Dispose();
    var file=Directory.GetFiles(dir.FullName,"*.jsonl",SearchOption.AllDirectories).Single();
    var lines = File.ReadAllLines(file);
    Require(lines.Length == 6, "Write one late map and a terminal marker");
    using var start = JsonDocument.Parse(lines[0]);
    using var location = JsonDocument.Parse(lines[3]);
    using var end = JsonDocument.Parse(lines[5]);
    Require(end.RootElement.GetProperty("playerProfileId").GetString() == "my-profile", "Attach late local identity to the raid footer");
    Require(start.RootElement.GetProperty("stage").GetString() == "raid-start" &&
        location.RootElement.GetProperty("map").GetString() == "factory4_day" &&
        end.RootElement.GetProperty("stage").GetString() == "diagnostics-end", "Ordered lifecycle");
    if (args is ["--export", var destination]) File.Copy(file,destination,true);
    using var row=JsonDocument.Parse(lines[2]);
    Require(row.RootElement.GetProperty("Raid").GetString()==journal.Raid && row.RootElement.GetProperty("Stage").GetString()=="shot" &&
        row.RootElement.GetProperty("Target").GetString()=="manual-target" && row.RootElement.GetProperty("Action").GetString()=="Suppress",
        "Flush the raid identity, shot target and combat decision to the journal.");
    Require(!journal.Recording && journal.Count("one","S04","started")==0,"Closed world state leaked.");
    using var next=new TacticalRaidJournal();
    Require(next.Raid!=journal.Raid,"New raids must not reuse identity.");
    var fresh = new List<TacticalRaidJournal.Entry>();
    next.Observed += fresh.Add;
    journal.Record(first,"decision","accepted","Cover");
    next.Record(first,"decision","accepted","Cover");
    Require(fresh.Count == 1 && fresh[0].Sequence == 1 && fresh[0].Raid == next.Raid &&
        next.Count("one","Cover","accepted") == 1 && journal.Count("one","Cover","accepted") == 0,
        "A former observer failure and a late callback cannot affect the next raid");
}
finally { dir.Delete(true); }
Console.WriteLine("Journal disabled, subscribers, counters, weapon phases, ownership, JSONL and world teardown passed.");

namespace UnityEngine { public static class Time { public static float time => 1f; public static float realtimeSinceStartup => 1.5f; } }
namespace BepInEx { public static class Paths { public static string BepInExRootPath; } }
namespace SAIN
{
    public static class Logger { public static void LogWarning(string _) { } }
    public static class SAINPlugin { public static StubPreset LoadedPreset=new(); }
    public class StubPreset { public Info Info = new(); public Settings GlobalSettings=new(); }
    public class Info { public string Name = "test"; }
    public class Settings { public global::SAIN.Preset.Shared.GlobalSettings.Categories.General.GeneralSettings General=new(); }
}
namespace SAIN.Preset.Server { static class ServerConfigClient { public static SAIN.Info Tactics => null; } }
namespace SAIN.Preset.Shared.GlobalSettings.Categories.General
{
    public class GeneralSettings { public bool WriteTacticalJournal, QuietLogging; public DiagnosticLogLevel LogLevel = DiagnosticLogLevel.Debug; }
}
namespace SAIN.Components
{
    public class BotComponent { public string ProfileId; public Enemy GoalEnemy; }
    public class Enemy { public string EnemyProfileId; }
}
