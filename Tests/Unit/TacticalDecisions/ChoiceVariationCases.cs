using SAIN.Preset.Shared.GlobalSettings.Categories.General;
using SAIN.Preset.Shared.Models.Preset.Personalities;
using SAIN.SAINComponent.Classes.Decision;

internal static class ChoiceVariationCases
{
    internal static void Run()
    {
        var settings = new GeneralSettings { AllowTacticalMistakes = false };
        var variation = new CombatChoiceVariation();
        int checks = 0;
        void Check(bool value, string message)
        {
            if (!value) throw new Exception(message);
            checks++;
        }
        CombatRanking Choose(bool visible, double t, double second = 59, double third = 58)
        {
            var ranking = new CombatRanking();
            ranking.Add(CombatTactic.Push, 60);
            ranking.Add(CombatTactic.Hold, second);
            ranking.Add(CombatTactic.Flank, third);
            ranking.Add(CombatTactic.Search, 1);
            ranking.Sort();
            variation.Apply(ranking, "DEV", "contact", EPersonality.Normal, settings, visible, t);
            return ranking;
        }
        var outcomes = new HashSet<CombatTactic>();
        for (int i = 0; i < 128; i++) outcomes.Add(Choose(false, i)[0]);
        Check(outcomes.SetEquals([CombatTactic.Push, CombatTactic.Hold, CombatTactic.Flank]), "weighted top three");
        for (int i = 0; i < 48; i++)
        {
            Check(Choose(true, i)[0] == CombatTactic.Push, "visible choices remain ranked");
            Check(Choose(false, i, 5, 5)[0] == CombatTactic.Push, "weak alternatives excluded");
        }
        settings.UseDecisionVariety = false;
        settings.AllowTacticalMistakes = true;
        settings.TacticalMistakeChances[EPersonality.Normal] = 1;
        var chosen = Choose(true, 200)[0];
        Check(variation.MistakeDraw is { Pick: > 0, First: 0 } && variation.VarietyDraw == null, "A05 captures the actual roll");
        Check(chosen != CombatTactic.Push && chosen == Choose(true, 204.99)[0], "five-second verdict");
        Check(variation.MistakeDraw == null, "a cached verdict is not a new random opportunity");
        Check(Choose(true, 205, 24.9, 23)[0] == CombatTactic.Push, "cost above 35");
        Check(Choose(false, 205, 0, 0)[0] == CombatTactic.Push, "no positive fallback");
        foreach (bool visible in new[] {true,false})
        {
            bool exercised = false;
            for (int episode = 0; episode < 128; episode++)
            {
                var ranked = Choose(visible, 220 + episode * 6);
                if (ranked[0] != CombatTactic.Flank) continue;
                Check(ranked[1] == CombatTactic.Hold && ranked[2] == CombatTactic.Push,
                    "refusing the promoted third choice must leave the original second choice next");
                exercised = true;
                break;
            }
            Check(exercised, "exercise the third-choice mistake with this visibility");
        }
        var retained = Choose(false, 210);
        retained.Retain(CombatTactic.Search, 8, 60);
        Check(retained[0] != CombatTactic.Search, "retention compares to highest score");
        Console.WriteLine($"{checks} choice variation checks passed.");
    }
}
