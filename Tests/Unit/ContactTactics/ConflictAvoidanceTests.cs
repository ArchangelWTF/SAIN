using SAIN.SAINComponent.Classes.Tactics.Contact;

internal static class ConflictAvoidanceTests
{
    internal static int Run()
    {
        int checks = 0;
        void Check(bool ok, string label)
        {
            if (!ok) throw new Exception("Conflict avoidance: " + label);
            checks++;
        }
        var remote = new RemoteReport();
        Check(!remote.Duplicate(0, 192*192, 10, 28, 1, false), "First report is useful");
        for (int t = 1; t < 180; t++)
            Check(remote.Duplicate(t, 192*192, 11, 28, 2, false), "Repeated rooftop ping must not renew NANA-166's contact");
        Check(!remote.Duplicate(181, 190*190, 11, 24, 1, false), "A different floor is new evidence");
        Check(!remote.Duplicate(182, 190*190, 31, 24, 1, false), "A changed location is new evidence");
        Check(!remote.Duplicate(183, 70*70, 31, 24, 1, false), "Nearby reports always get through");
        Check(!remote.Duplicate(184, 190*190, 31, 24, 1, false), "Separated again");
        Check(!remote.Duplicate(240, 190*190, 31, 24, 1, false), "A quiet interval starts a new episode");
        Check(!remote.Duplicate(241, 190*190, 31, 24, 1, true), "Direct danger overrides deduplication");
        Check(!ContactHandoff.LocalReport(268*268,305*305),"Isolated Streets squadmate");
        Check(ContactHandoff.LocalReport(30*30,305*305) && ContactHandoff.LocalReport(268*268,30*30),"Nearby squad or local danger");
        Check(ContactHandoff.RemoteReportExpired(170,8,12), "Old report after squad separation");
        Check(!ContactHandoff.RemoteReportExpired(170,7,30), "Fresh report from a nearby member");
        Check(!ContactHandoff.RemoteReportExpired(60,40,40), "Nearby contact");
        Check(!ContactHandoff.RemoteReportExpired(170,10,5), "Recent personal contact");
        Check(ContactHandoff.Safe(false,1.5f,false,8,8), "Let a contact pass without an extra watch");
        Check(!ContactHandoff.Safe(true,8,false,8,9), "A nearby cover is not a withdrawal");
        Check(ContactHandoff.Safe(true,3,false,8,17), "Actual retreat");
        Check(!ContactHandoff.Safe(true,8,true,8,20) && !ContactHandoff.Safe(true,2,false,8,20),"Recent contact prevents handoff");
        var c = new ConflictAvoidanceConfig();
        Check(c.Enabled && c.ValuableLoot == 250000 && c.ChanceScale == 1, "defaults");
        foreach (var (personality, threshold) in new[]
        {
            ("Timmy", 250_000), ("Coward", 500_000), ("Rat", 500_000),
            ("SnappingTurtle", 500_000), ("Normal", 750_000), ("Unknown", 750_000),
            ("Chad", 1_250_000), ("Wreckless", 1_250_000), ("GigaChad", 2_000_000)
        })
            Check(c.CargoThreshold(personality) == threshold, personality + " cargo threshold");
        var saved = System.Text.Json.JsonSerializer.Deserialize<ConflictAvoidanceConfig>(
            """{"ValuableLoot":400000,"Enabled":true,"ChanceScale":0.5}""")!;
        saved.Validate();
        Check(saved.CargoThreshold("Rat") == 800_000 && saved.CargoThreshold("Chad") == 2_000_000
            && saved.ChanceScale == .5, "custom base in an existing preset");
        c.ValuableLoot = 10_000_000;
        Check(c.CargoThreshold("GigaChad") == 80_000_000, "maximum configured base");
        double Chance(string p, bool cargo=false, bool extract=false, bool hurt=false, bool scav=false, double scale=1) =>
            ConflictEncounter.Chance(p,cargo,extract,hurt,scav,scale);
        Check(Chance("Normal") == 0 && Chance("Rat") == 0, "no motive");
        Check(Chance("Coward",scav:true) > Chance("Rat",scav:true) && Chance("Rat",scav:true) > 0, "unaware scav");
        Check(Chance("Rat",cargo:true) > Chance("Normal",cargo:true)
            && Chance("Normal",cargo:true) > Chance("Chad",cargo:true), "personality");
        Check(Chance("Normal",extract:true) > 0 && Chance("Normal",hurt:true) > 0, "other motives alone");
        Check(Chance("Rat",true,true) > Chance("Rat",true), "cargo and extraction combine");
        Check(Chance("Coward",true,true,true,true,2) == .9 && Chance("Rat",true,scale:0) == 0, "chance bounds");
        var episode = new ConflictEncounter();
        Check(episode.FirstDecision(10), "new encounter");
        episode.Start(10,.9,.95,false,true,true);
        Check(episode.Action == AvoidanceAction.None && !episode.FirstDecision(11), "even a loaded coward can fight, no reroll");
        Check(!episode.FirstDecision(25) && episode.FirstDecision(100), "short occlusion and separate encounter");
        episode.Start(100,.5,.1,false,false,true);
        Check(episode.Continue(101,false,false,true) && episode.Action == AvoidanceAction.LetPass, "wait quietly");
        Check(!episode.CanLeaveContact(true,3,3) && !episode.CanLeaveContact(false,1,3)
            && !episode.CanLeaveContact(false,3,1) && episode.CanLeaveContact(false,3,3), "sight and fresh evidence protect contact");
        Check(!episode.Continue(102,false,true,true), "enemy turns toward waiting bot");
        Check(episode.FirstDecision(200), "new encounter after the interrupted wait");
        episode.Start(200,.6,.5,false,true,true);
        Check(episode.Action == AvoidanceAction.BreakContact && episode.Continue(201,false,true,true), "move to cover when leaving");
        Check(!episode.Continue(202,true,false,true) && !episode.FirstDecision(203), "incoming fire releases immediately without rerolling");
        episode.Start(250,.5,.1,true,true,false);
        Check(episode.Action == AvoidanceAction.None, "no defenseless freeze facing an enemy without cover");
        episode.Start(300,.5,.1,false,false,false);
        Check(!episode.Continue(312,false,false,false), "wait is bounded");
        episode.Start(400,.5,.1,true,true,true);
        Check(!episode.Continue(401,false,true,false), "lost cover restores SAIN");
        // Customs: the squad wanted to push 2.5 seconds into a four-second pass.
        var passing = new ConflictEncounter();
        passing.Start(36,.32,.01,false,false,true);
        Check(passing.Continue(38.5f,false,false,true) && passing.Action == AvoidanceAction.LetPass,
            "a quiet pass still owns the contact when the group wants to push");
        Check(!ContactHandoff.Safe(false,1.49f,false,0,9) && ContactHandoff.Safe(false,1.5f,false,0,9),
            "allow the final footstep to clear before releasing the contact");
        Check(!passing.Continue(39,true,false,true) && !passing.Continue(39.1f,false,false,true),
            "danger interrupts the pass and it cannot resume on the next tick");
        var m = new FightWithdrawal();
        m.Death(10, 1, "first", 1, "killer");
        Check(m.NewCause(10,false,false,false) == WithdrawalCause.AllyLost, "first observed loss in trio");
        m.Death(11, 1, "first", 1, "killer");
        Check(m.NewCause(11,false,false,false) == 0, "duplicate death does not redraw");
        m.Death(13, 1, "second", 0, "killer");
        Check(m.NewCause(13,true,false,false) == WithdrawalCause.SquadWiped, "one survivor takes precedence over simultaneous numerical disadvantage");
        Check(m.NewCause(14,true,false,false) == 0, "a declined draw stays declined");
        var defaults = new ConflictAvoidanceConfig();
        foreach (var (who, odds) in new[] { ("Coward",.75), ("Rat",.60), ("Normal",.30), ("Chad",.10) })
            Check(Math.Abs(FightWithdrawal.Chance(defaults,who,WithdrawalCause.SquadWiped,false,false,false)-odds)<1e-8, who+" solo survivor");
        Check(FightWithdrawal.Chance(defaults,"Rat",WithdrawalCause.LastAlly,false,false,false) < .6, "duo is a smaller shock");
        Check(Math.Abs(FightWithdrawal.Chance(defaults,"Rat",WithdrawalCause.SquadWiped,true,true,true)-.425)<1e-8,
            "cargo and extract favour escape, vulnerable observed killer favours trade");
        m.Begin(14,"last-squadmate-down",25);
        m.Contact(24,1);
        m.ReachedCover(25,25); m.ReachedCover(47,25);
        Check(m.Active(49) && !m.Active(51), "25 s from first cover; switching targets cannot renew it");
        Check(m.NewCause(51,false,true,false) == WithdrawalCause.LowAmmo && m.NewCause(52,false,true,true) == WithdrawalCause.Untreated,
            "supplies are distinct material changes");
        m.Death(55,2,"first",0,"other");
        Check(m.NewCause(55,false,false,false,false) == 0 && m.NewCause(55,false,false,false) == WithdrawalCause.LastAlly, "new squad, loss switch and duo");
        m.Contact(130,2);
        Check(m.NewCause(130,true,false,false) == WithdrawalCause.Outnumbered, "a separate fight may reconsider");
        Check(saved.WithdrawDuringCombat && saved.WithdrawOnLoss && saved.WithdrawalTime == 25, "existing config receives new defaults");
        return checks;
    }
}
