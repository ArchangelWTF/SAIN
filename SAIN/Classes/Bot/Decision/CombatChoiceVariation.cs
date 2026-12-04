using System;
using SAIN.Preset.Shared.GlobalSettings.Categories.General;
using SAIN.Preset.Shared.Models.Preset.Personalities;

namespace SAIN.SAINComponent.Classes.Decision;

// zzap A04/A05 as used by COMET. A weighted pick and a mistake cannot both reorder a decision.
internal sealed class CombatChoiceVariation
{
    private struct Verdict
    {
        internal CombatTactic Best;
        internal CombatTactic? Alternative;
        internal double Until;
    }

    private Verdict hiddenVerdict, visibleVerdict;
    private Random mistakeDice;
    private string contact;
    private int encounter;
    private uint varietySeed;

    internal void Apply(CombatRanking ranking, string actor, string target, EPersonality personality,
        GeneralSettings settings, bool visible, double now)
    {
        if (ranking.Count < 2) return;
        double intensity = settings.HiddenChoiceIntensity;
        if (!visible && settings.UseDecisionVariety && intensity > 0 && intensity <= 3)
        {
            if (contact != target || encounter == 0)
            {
                contact = target;
                varietySeed = Hash(actor + "|hidden|" + target + "|" + (++encounter));
                if (varietySeed == 0) varietySeed = 0x9e3779b9;
            }
            int choice = Weighted(ranking, 6 * intensity * PersonalityScale(personality));
            if (choice > 0)
            {
                ranking.Prefer(choice);
                return;
            }
        }
        if (!settings.AllowTacticalMistakes || ranking.Score(ranking[1]) <= 0) return;
        double probability = Probability(settings, personality);
        if (!(probability > 0)) return;
        ref var verdict = ref (visible ? ref visibleVerdict : ref hiddenVerdict);
        if (now >= verdict.Until || verdict.Best != ranking[0])
        {
            mistakeDice ??= new Random((int)(Hash(actor + "|mistake") & 0x7fffffff));
            verdict = new Verdict { Best = ranking[0], Until = now + 5 };
            if (mistakeDice.NextDouble() < probability)
                verdict.Alternative = ranking.Count > 2 && ranking.Score(ranking[2]) > 0 && mistakeDice.NextDouble() < .3
                    ? ranking[2] : ranking[1];
        }
        for (int i = 1; i < ranking.Count; i++)
        {
            var option = ranking[i];
            if (option == verdict.Alternative && ranking.Score(option) > 0 && ranking.Score(ranking[0]) - ranking.Score(option) <= 35)
            {
                ranking.SwapFirst(i);
                break;
            }
        }
    }

    internal static double Probability(GeneralSettings settings, EPersonality personality)
    {
        if (!settings.AllowTacticalMistakes) return 0;
        float chance = settings.TacticalMistakeChances?.TryGetValue(personality, out var value) == true ? value : .05f;
        return Math.Clamp(chance, 0f, 1f) * Math.Clamp(settings.TacticalMistakeMultiplier, 0f, 3f);
    }

    private int Weighted(CombatRanking ranking, double temperature)
    {
        double best = ranking.Score(ranking[0]);
        if (ranking.Score(ranking[1]) <= 5) return 0;
        double second = Math.Exp((ranking.Score(ranking[1]) - best) / temperature);
        double third = ranking.Count > 2 && ranking.Score(ranking[2]) > 5
            ? Math.Exp((ranking.Score(ranking[2]) - best) / temperature) : 0;
        varietySeed ^= varietySeed << 13;
        varietySeed ^= varietySeed >> 17;
        varietySeed ^= varietySeed << 5;
        double roll = varietySeed / 4294967296d * (1 + second + third);
        return roll < 1 ? 0 : roll < 1 + second ? 1 : 2;
    }

    private static double PersonalityScale(EPersonality p) => p switch
    {
        EPersonality.Wreckless => 2, EPersonality.GigaChad => 1.5, EPersonality.Chad => 1.2,
        EPersonality.SnappingTurtle => .6, EPersonality.Rat or EPersonality.Coward => .5, _ => 1
    };

    private static uint Hash(string value)
    {
        uint hash = 2166136261;
        foreach (char c in value) hash = unchecked((hash ^ c) * 16777619);
        return hash;
    }
}
