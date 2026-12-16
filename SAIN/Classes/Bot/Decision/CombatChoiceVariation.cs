using System;
using SAIN.Preset.Shared.GlobalSettings.Categories.General;
using SAIN.Preset.Shared.Models.Preset.Personalities;

namespace SAIN.SAINComponent.Classes.Decision;

// zzap A04/A05 as used by COMET. A weighted pick and a mistake cannot both reorder a decision.
internal sealed class CombatChoiceVariation
{
    internal readonly struct Draw(double roll, double first, double second, double third, int pick)
    {
        internal readonly double Roll = roll;
        internal readonly double First = first;
        internal readonly double Second = second;
        internal readonly double Third = third;
        internal readonly int Pick = pick;
    }

    internal Draw? VarietyDraw { get; private set; }
    internal Draw? MistakeDraw { get; private set; }

    private struct Verdict
    {
        internal CombatTactic Best;
        internal CombatTactic? Alternative;
        internal double Until;
    }

    private Verdict _hiddenVerdict;
    private Verdict _visibleVerdict;
    private Random _mistakeDice;
    private string _contact;
    private int _encounter;
    private uint _varietySeed;

    internal void EndContact()
    {
        // Keep the bot's encounter count and mistake stream across combat handoffs.
        _contact = null;
        _varietySeed = 0;
        _hiddenVerdict = _visibleVerdict = default;
        VarietyDraw = MistakeDraw = null;
    }

    internal void Apply(
        CombatRanking ranking,
        string actor,
        string target,
        EPersonality personality,
        GeneralSettings settings,
        bool visible,
        double now
    )
    {
        VarietyDraw = MistakeDraw = null;
        if (ranking.Count < 2)
        {
            return;
        }

        double intensity = settings.HiddenChoiceIntensity;
        if (!visible && settings.UseDecisionVariety && intensity > 0 && intensity <= 3)
        {
            if (_contact != target || _varietySeed == 0)
            {
                _contact = target;
                _varietySeed = Hash(actor + "|hidden|" + target + "|" + (++_encounter));
                if (_varietySeed == 0)
                {
                    _varietySeed = 0x9e3779b9;
                }
            }

            int choice = Weighted(ranking, 6 * intensity * PersonalityScale(personality));
            if (choice > 0)
            {
                ranking.Prefer(choice);
                return;
            }
        }

        if (!settings.AllowTacticalMistakes || ranking.Score(ranking[1]) <= 0)
        {
            return;
        }

        double probability = Probability(settings, personality);
        if (!(probability > 0))
        {
            return;
        }

        ref var verdict = ref (visible ? ref _visibleVerdict : ref _hiddenVerdict);
        if (now >= verdict.Until || verdict.Best != ranking[0])
        {
            _mistakeDice ??= new Random((int)(Hash(actor + "|mistake") & 0x7fffffff));
            verdict = new Verdict { Best = ranking[0], Until = now + 5 };
            double roll = _mistakeDice.NextDouble();
            bool third = ranking.Count > 2 && ranking.Score(ranking[2]) > 0;
            int pick =
                roll >= probability ? 0
                : third && _mistakeDice.NextDouble() < .3 ? 2
                : 1;
            if (pick > 0)
            {
                verdict.Alternative = ranking[pick];
            }

            double p = Math.Min(1d, probability);
            MistakeDraw = new(roll, 1d - p, third ? .7 * p : p, third ? .3 * p : 0d, pick);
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
        if (!settings.AllowTacticalMistakes)
        {
            return 0;
        }

        float chance = settings.TacticalMistakeChances?.TryGetValue(personality, out var value) == true ? value : .05f;
        return Math.Clamp(chance, 0f, 1f) * Math.Clamp(settings.TacticalMistakeMultiplier, 0f, 3f);
    }

    private int Weighted(CombatRanking ranking, double temperature)
    {
        double best = ranking.Score(ranking[0]);
        if (ranking.Score(ranking[1]) <= 5)
        {
            return 0;
        }

        double second = Math.Exp((ranking.Score(ranking[1]) - best) / temperature);
        double third = ranking.Count > 2 && ranking.Score(ranking[2]) > 5 ? Math.Exp((ranking.Score(ranking[2]) - best) / temperature) : 0;
        _varietySeed ^= _varietySeed << 13;
        _varietySeed ^= _varietySeed >> 17;
        _varietySeed ^= _varietySeed << 5;
        double total = 1 + second + third;
        double unit = _varietySeed / 4294967296d;
        double roll = unit * total;
        int choice =
            roll < 1 ? 0
            : roll < 1 + second ? 1
            : 2;
        VarietyDraw = new(unit, 1 / total, second / total, third / total, choice);
        return choice;
    }

    private static double PersonalityScale(EPersonality p)
    {
        return p switch
        {
            EPersonality.Wreckless => 2,
            EPersonality.GigaChad => 1.5,
            EPersonality.Chad => 1.2,
            EPersonality.SnappingTurtle => .6,
            EPersonality.Rat or EPersonality.Coward => .5,
            _ => 1,
        };
    }

    private static uint Hash(string value)
    {
        uint hash = 2166136261;
        foreach (char c in value)
        {
            hash = unchecked((hash ^ c) * 16777619);
        }

        return hash;
    }
}
