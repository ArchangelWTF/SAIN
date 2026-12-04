using System.Numerics;
using SAIN.Preset.Shared.GlobalSettings.Categories;
using SAIN.Preset.Shared.Models.Preset.Personalities;
using SAIN.SAINComponent.Classes.Decision;

internal static class FearCases
{
    internal static void Run()
    {
        var s = new TacticalFearSettings();
        int checks = 0;
        void Check(bool value, string condition)
        {
            if (!value) throw new Exception("Fear: " + condition);
            checks++;
        }
        void Near(double a, double b, string condition) => Check(Math.Abs(a-b)<1e-9, condition);
        Near(CombatFear.Level(s,EPersonality.Normal,1,false,false,false,0), .1, "calm");
        Near(CombatFear.Level(s,EPersonality.Normal,.35,true,true,true,.25), 1, "saturated");
        Near(CombatFear.Level(s,EPersonality.Wreckless,.35,true,true,true,.25), (.25*.65+.3+.15+.1+.25)*.3, "sensitivity");
        Near(CombatFear.Level(s,EPersonality.Coward,1,false,false,false,0), .35, "immediate recovery");
        Near(CombatFear.Level(s,(EPersonality)999,1,false,false,false,0), .1, "unknown personality");
        s.Enabled=false;
        Near(CombatFear.Level(s,EPersonality.Coward,.1,true,true,true,1), 0, "disabled");
        var history = new CombatFearHistory();
        object own = new(), other = new();
        history.Record(own, Vector3.Zero, true, 10);
        Check(history.SawGroupLoss(own, new(39.99f,0,0), 39.9, 30), "inside time and distance");
        Check(!history.SawGroupLoss(other, Vector3.Zero, 11, 30), "other group");
        Check(!history.SawGroupLoss(own, new(40,0,0), 11, 30), "40 metre boundary");
        Check(!history.SawGroupLoss(own, Vector3.Zero, 40, 100), "30 second boundary");
        Check(!history.SawGroupLoss(own, Vector3.Zero, 15, 5), "shorter preset memory");
        Near(history.PlayerStreak(true,309.99), .05, "recent human kill");
        Near(history.PlayerStreak(true,310), 0, "expired kill");
        Near(history.PlayerStreak(false,11), 0, "AI opponent");
        for(int i=0;i<64;i++) history.Record(other,Vector3.Zero,true,11);
        Check(!history.SawGroupLoss(own,Vector3.Zero,12,30), "bounded history");
        Near(history.PlayerStreak(true,12),.25,"streak cap");
        Near(new CombatFearHistory().PlayerStreak(true,12),0,"new raid");
        var frame = new CombatContact { Health=1,Ammo=1,PathLength=10,KnownDistance=10 };
        var ranking = new CombatRanking();
        CombatUtilityScores.Hidden(ranking,frame,.5,0,false);
        double push = ranking.Score(CombatTactic.Push), retreat = ranking.Score(CombatTactic.FallBack);
        frame.Fear=.5;
        CombatUtilityScores.Hidden(ranking,frame,.5,0,false);
        Near(ranking.Score(CombatTactic.Push)-push,-20,"push delta");
        Near(ranking.Score(CombatTactic.FallBack)-retreat,25,"fallback delta");
        Console.WriteLine($"{checks} tactical fear and raid memory checks passed.");
    }
}
