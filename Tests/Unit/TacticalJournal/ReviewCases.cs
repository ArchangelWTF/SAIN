using Newtonsoft.Json.Linq;
using SAIN.Components;
using SAIN.Interop;
using UnityEngine;

internal static class ReviewCases
{
    internal static void Verify(string[] args)
    {
        int checks=0;
        void Check(bool state,string why){ if(!state)throw new Exception(why);checks++; }
        var entries=new List<JObject>();var summaries=new List<JObject>();
        void Event(string json)=>entries.Add(JObject.Parse(json));
        void Summary(string json)=>summaries.Add(JObject.Parse(json));
        void Broken(string json)=>throw new InvalidOperationException("test observer");
        var bot=new BotComponent {ProfileId="one",Nickname="One",GoalEnemy=new(){EnemyProfileId="two"}};
        using(var absent=new TacticalRaidJournal()) {
            absent.EnableReplay(true,true);absent.UpdateLocation("Factory");
            Check(!absent.Recording,"No public reader");
        }
        TacticalDecisions.Published+=Broken;TacticalDecisions.Published+=Event;TacticalDecisions.SummaryPublished+=Summary;
        try {
            using(var quiet=new TacticalRaidJournal()){
                quiet.EnableReplay(false,false);quiet.Record(bot,"maneuver","started","D15");quiet.UpdateLocation("Factory");
                Check(!quiet.Recording && entries.Count==0,"Quiet remains dormant with two listeners");
            }
            using(var essential=new TacticalRaidJournal()){
                essential.EnableReplay(true,false);essential.UpdateLocation(null);
                essential.Record(bot,"action","requested","Search",feature:"A03");
                essential.Record(bot,"weapon","in hands","rifle");essential.UpdateLocation("Factory");
                TacticalDecisions.FlushPending();essential.Dispose();
                Check(entries.Count==4 && !summaries.Any() && entries.Any(x=>(string)x["stage"]=="raid-location"),"Essential, map discovery and separate summaries");
            }
            entries.Clear();Time.realtimeSinceStartup=10;
            using var previous=new TacticalRaidJournal();previous.EnableReplay(false,true);previous.UpdateLocation("Customs");
            previous.Record(bot,"action","requested","Search",feature:"A03",action:"Search");
            previous.Record(bot,"action","accepted","Search",feature:"A03",action:"Search");
            previous.Record(bot,"action","started","Search",feature:"A03",action:"Search");
            previous.Record(bot,"combat","hit","arm",7,"two",action:"Search");
            previous.Record(bot,"weapon","ready","rifle");
            previous.Record(bot,"control","native","external");
            previous.Record(bot,"combat","shot",target:"two",action:"Suppress");
            Check(previous.Review.CountShot("one"),"First confirmed shot detailed");
            previous.Review.Shot("one","One","two","manual",false,true,false,"Suppress",true,2,true,"Suppress");
            bot.Nickname="renamed";bot.GoalEnemy.EnemyProfileId="other";
            Time.realtimeSinceStartup=10.4f;Check(!previous.Review.CountShot("one"),"Rate limited before one second");
            Time.realtimeSinceStartup=11;Check(previous.Review.CountShot("one"),"One second inclusive");
            Time.realtimeSinceStartup=15;Check(previous.Review.CountShot("one"),"Five-second window rollover");
            TacticalDecisions.FlushPending();
            var shot=entries.Single(x=>(string)x["stage"]=="shot-detail");
            Check((double)shot["realtime"]==10 && (bool)shot["shot"]["ads"] && (string)shot["name"]=="One" &&
                (string)shot["target"]=="two" && !(bool)shot["shot"]["visible"] && !(bool)shot["shot"]["canShoot"] &&
                (bool)shot["shot"]["eyeLine"] && (string)shot["shot"]["manualReason"]=="Suppress","ADS, hidden manual target, eye, muzzle and immutable queued identity");
            using var later=new TacticalRaidJournal();later.EnableReplay(true,false);
            previous.Dispose();
            Check(TacticalDecisions.GetRaidSession()==later.Raid,"Closing previous owner retains current");
            Check(entries.All(x=>(string)x["session"]==previous.Raid) && entries.Select(x=>(long)x["sequence"]).SequenceEqual(entries.Select(x=>(long)x["sequence"]).OrderBy(i=>i).Distinct()),"FIFO, stable sequence and raid identity");
            Check(entries.Where(x=>(string)x["stage"]=="shot-summary").Select(x=>(int)x["combatJournal"]["totalShots"]).SequenceEqual(new[]{3,1}),"5 second summary plus residual burst");
            Check(summaries.Select(x=>(string)x["feature"]).ToHashSet().SetEquals(new[]{"T01","T02","T03","T04"}),"Four extended summaries");
            foreach(var report in summaries) {
                var body=report[(string)report["feature"]=="T02"?"tacticCounters":"journalReport"];
                Check((int)body["version"]==1 && (int)body["parts"]>0 && (bool)body["sawCleanup"] && (bool)body["complete"],"Report observes closure "+report.ToString(Newtonsoft.Json.Formatting.None));
            }
            Check(summaries.Any(x=>x.ToString().Contains("Search")) && summaries.Any(x=>x.ToString().Contains("native")),"Actual action and control rows");
            if(args is ["--review-export",var file])File.WriteAllLines(file,entries.Concat(summaries).Select(x=>x.ToString(Newtonsoft.Json.Formatting.None)));
            later.Record(bot,"maneuver","started","D15");later.Dispose();
            Check((string)entries.Last()["session"]==later.Raid && TacticalDecisions.GetRaidSession()==null,"Next raid remains usable");
        } finally { TacticalDecisions.Published-=Broken;TacticalDecisions.Published-=Event;TacticalDecisions.SummaryPublished-=Summary;Time.realtimeSinceStartup=1.5f; }
        Console.WriteLine($"{checks} review modes, session identity, event snapshots and reports passed.");
    }
}
