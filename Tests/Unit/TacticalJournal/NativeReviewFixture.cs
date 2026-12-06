using SAIN.Components;
using UnityEngine;

// Loaded by the optional Raid Review delivery integration to exercise its production subscriber.
public static class NativeReviewFixture
{
    public static void Run(Action finishRecording)
    {
        var directory=Environment.GetEnvironmentVariable("SAIN_REVIEW_FIXTURE");
        if (!string.IsNullOrEmpty(directory))
        {
            BepInEx.Paths.BepInExRootPath=directory;
            SAIN.SAINPlugin.LoadedPreset.GlobalSettings.General.WriteTacticalJournal=true;
        }
        using var raid = new TacticalRaidJournal();
        raid.EnableReplay(true,true);
        Time.realtimeSinceStartup=19;
        raid.UpdateLocation(null);
        var bot=new BotComponent { ProfileId="one",Nickname="One",GoalEnemy=new(){EnemyProfileId="target"} };
        raid.Record(bot,"action","requested","Search",feature:"A03");
        raid.Record(bot,"action","accepted","Search",feature:"A03");
        raid.Record(bot,"action","started","Search",feature:"A03");
        raid.Record(bot,"weapon","ready","mag");
        raid.Record(bot,"control","native","external");
        raid.Record(bot,"combat","hit","arm",9,action:"Search");
        Time.realtimeSinceStartup=20;
        raid.UpdateLocation("Factory");
        finishRecording();
    }
}
