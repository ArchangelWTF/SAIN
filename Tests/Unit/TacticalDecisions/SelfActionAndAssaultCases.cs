using SAIN.SAINComponent.Classes.Decision;

internal static class SelfActionAndAssaultCases
{
    internal static void Run()
    {
        int checks = 0, draws = 0;
        double Draw() { draws++; return .7; }
        void Check(bool ok, string detail)
        {
            if (!ok) throw new Exception(detail);
            checks++;
        }
        var choices = new SelfActionVariation();
        Check(!choices.HoldTreatment(10, 1, true, Draw) && !choices.HoldReload(10, 1, 0, true, Draw)
            && !choices.HoldReload(10, 1, .6, false, Draw) && !choices.HoldReload(10, 1, 1, true, Draw) && draws == 0,
            "urgent treatment, empty/full weapon and absent contact keep native priority");
        Check(choices.HoldTreatment(10, 1, false, Draw) && choices.HoldReload(10.5, 1, .4, true, Draw) && draws == 2,
            "independent opportunities for medical and reload decisions");
        Check(!choices.HoldTreatment(10.2, 1, true, Draw) && !choices.HoldReload(10.8, 1, .1, true, Draw),
            "urgency overrides an existing wait immediately");
        Check(choices.HoldTreatment(10.9, 1, false, Draw) && !choices.HoldTreatment(11, 1, false, Draw)
            && choices.HoldReload(11.4, 1, .4, true, Draw) && !choices.HoldReload(11.5, 1, .4, true, Draw)
            && draws == 2, "bounded waits preserve the viable native fallback without rerolling");
        Check(!choices.HoldTreatment(15, .1, false, Draw) && draws == 3 &&
            !choices.HoldReload(16, 0, .4, true, Draw) && draws == 3, "new opportunity and disabled setting");
        var gate = new SquadAssaultWillingness();
        var boss = new EnemyIdentity(ContactRole.Boss);
        var early = new EnemyRoleAssessment(boss, default, .1, 0, 0);
        var late = new EnemyRoleAssessment(boss, default, .95, 0, 2);
        double earlyCaution = early.Caution(.2), lateCaution = late.Caution(.2);
        Check(SquadAssaultWillingness.Chance(.8, 0) == .8 &&
            SquadAssaultWillingness.Chance(.8, earlyCaution) < SquadAssaultWillingness.Chance(.8, lateCaution),
            "role, raid progress and nearby help change actual participation chance");
        Check(gate.Accept("ordinary", 10, 1, 0, Draw) && draws == 3, "vanilla assault keeps its guaranteed decision");
        Check(!gate.Accept("boss", 10, 1, earlyCaution, Draw) && !gate.Accept("boss", 11, 1, earlyCaution, Draw)
            && draws == 4, "one stable draw for the same assault opportunity");
        Check(gate.Accept("boss", 12, 1, lateCaution, Draw) && draws == 4,
            "a live change in recognized support can release the same commitment");
        Check(!gate.Accept("next", 13, 1, earlyCaution, Draw) && !gate.Accept("next", 33, 1, earlyCaution, Draw)
            && draws == 6, "new target or expired opportunity rerolls");
        Console.WriteLine($"{checks} medical, reload and squad assault scenarios passed.");
    }
}
