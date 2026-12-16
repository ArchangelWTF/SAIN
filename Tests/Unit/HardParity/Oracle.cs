#if DONOR
using Comet.Core;
using SAIN.SAINComponent.Classes.Decision;

internal static class Oracle
{
    // Set CometReference to the archived COMET server DLL to run these independent comparisons.
    internal static void Compare()
    {
        var hard = DifficultyPresets.Create("Hard");
        int reloads=0, treatments=0;
        var timing=new ReloadTimingPolicy();
        var pistol=new PistolSwapPolicy();
        var ready=new PistolSwapFrame {PrimaryInHands=true,Loaded=8,Pistol="holster"};
        foreach (int loaded in new[] {0,2,9,10,29,30,40,60,79})
        foreach (double age in new[] {0,1.99,2,10})
        foreach (double distance in new[] {5,10,14.99,15,24.99,25,29.99,30,40})
        for (int flags=0;flags<32;flags++)
        {
            bool Flag(int bit) => (flags & (1<<bit))!=0;
            var f=new ReloadTimingFrame {Now=10,Target="enemy",Weapon="main",Loaded=loaded,Capacity=100,Visible=Flag(0),Protected=Flag(1),
                Looking=Flag(2),BusyObserved=Flag(3),Incoming=Flag(4),SightAge=age,ContactAge=age,Distance=distance};
            timing.Evaluate(f,hard.ReloadTiming);
            pistol.Evaluate(f,ready,timing.Trace,hard.PistolSwap);
            var donor=timing.Trace;
            double sidearm=pistol.Trace.PistolScore;
            var ranked=CombatCareChoice.RankReload(CombatCareChoice.AmmoRatio(loaded,100),f.Visible,f.Protected,age,distance,f.Looking,f.BusyObserved,f.Incoming);
            if (ranked.ReloadBeforeHold!=(donor.ReloadScore>=donor.HoldScore) ||
                ranked.PistolBeforeHold!=(sidearm>0 && sidearm>donor.HoldScore) ||
                ranked.PistolFirst!=(sidearm>0 && sidearm>Math.Max(donor.ReloadScore,donor.HoldScore)))
                throw new Exception($"Reload mismatch: {loaded} rounds, age {age}, distance {distance}, flags {flags}");
            reloads++;
        }
        var random=new Random(672);
        for (int i=0;i<20000;i++)
        {
            bool Bit()=>random.Next(2)==1;
            double Pick(params double[] values)=>values[random.Next(values.Length)];
            var f=new MedicalFrame { Health=Pick(.1,.35,.7,1), SinceHit=Pick(0,.499,.5,1.99,2,60),
                Quiet=Pick(0,3,10,25,60), Nearest=Pick(0,10,25,40,100), Meds=random.Next(5),
                ReachedCover=Bit(), ProtectiveCover=Bit(), Visible=Bit(), Footsteps=Bit(),
                InHisView=Bit(), RunningToCover=Bit(), LegsHold=Bit(), CoverTowardHim=Bit() };
            foreach (string act in new[] {"FirstAid","Stims","Surgery"})
                f.Options.Add(new MedicalOption { Action=act,Usable=Bit(),Duration=3 });
            var candidate=new CombatCareChoice { Health=f.Health, SinceHit=f.SinceHit, Quiet=f.Quiet, Distance=f.Nearest,
                Meds=f.Meds,Cover=f.ReachedCover && f.ProtectiveCover,Visible=f.Visible,Footsteps=f.Footsteps,
                Exposed=f.InHisView,Running=f.RunningToCover,LegsHold=f.LegsHold,CoverTowardEnemy=f.CoverTowardHim };
            string actual=candidate.Choose(f.Options[0].Usable,f.Options[1].Usable,f.Options[2].Usable).ToString();
            string expected=new MedicalChoice().Evaluate(f,hard.MedicalChoice).NaturalChoice;
            if ((actual=="None"?"Wait":actual)!=expected) throw new Exception($"Medical frame {i}: expected {expected}, got {actual}");
            treatments++;
        }
        Console.WriteLine($"Archived COMET Hard comparison passed: {reloads} three-way weapon rankings and {treatments} medical decisions.");
    }
}
#endif
