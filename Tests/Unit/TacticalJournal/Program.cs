using SAIN.Components;
using System.Text.Json;

static void Require(bool state,string message)
{
    if (!state) throw new Exception(message);
}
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
var dir=Directory.CreateTempSubdirectory("sain-journal-");
try
{
    BepInEx.Paths.BepInExRootPath=dir.FullName;
    SAIN.SAINPlugin.LoadedPreset.GlobalSettings.General.WriteTacticalJournal=true;
    journal.Record(first,"combat","shot");
    journal.Dispose();
    var file=Directory.GetFiles(dir.FullName,"*.jsonl",SearchOption.AllDirectories).Single();
    using var row=JsonDocument.Parse(File.ReadAllLines(file).Single());
    Require(row.RootElement.GetProperty("Raid").GetString()==journal.Raid && row.RootElement.GetProperty("Stage").GetString()=="shot",
        "Flush a real JSONL file with the raid identity.");
    Require(!journal.Recording && journal.Count("one","S04","started")==0,"Closed world state leaked.");
    using var next=new TacticalRaidJournal();
    Require(next.Raid!=journal.Raid,"New raids must not reuse identity.");
}
finally { dir.Delete(true); }
Console.WriteLine("Journal disabled, subscribers, counters, weapon phases, ownership, JSONL and world teardown passed.");

namespace UnityEngine { public static class Time { public static float time => 1f; } }
namespace BepInEx { public static class Paths { public static string BepInExRootPath; } }
namespace SAIN
{
    public static class Logger { public static void LogWarning(string _) { } }
    public static class SAINPlugin { public static Preset LoadedPreset=new(); }
    public class Preset { public Settings GlobalSettings=new(); }
    public class Settings { public General General=new(); }
    public class General { public bool WriteTacticalJournal; }
}
namespace SAIN.Components
{
    public class BotComponent { public string ProfileId; public Enemy GoalEnemy; }
    public class Enemy { public string EnemyProfileId; }
}
