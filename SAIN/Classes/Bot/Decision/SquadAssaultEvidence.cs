using SAIN.SAINComponent.Classes.EnemyClasses;

namespace SAIN.SAINComponent.Classes.Decision;

internal static class SquadAssaultEvidence
{
    // Both player and AI contacts expose the same personally observed clues to the decision.
    internal static float Score(OpponentObservation seen, float now, bool heardOpening)
    {
        bool Recent(OpponentClue o)
        {
            return o.Confidence > 0 && now >= o.ObservedAt && now - o.ObservedAt <= 12f;
        }

        float score = 0;
        if (Recent(seen.Body) && seen.Body.Value == "none-visible")
        {
            score += .3f;
        }

        if (Recent(seen.Head) && seen.Head.Value == "none-visible")
        {
            score += .15f;
        }

        if (Recent(seen.Weapon))
        {
            score += seen.Weapon.Value switch
            {
                "pistol" => .3f,
                "smg" => .05f,
                _ => 0f,
            };
        }

        if (Recent(seen.Injury) && seen.Injury.Value == "possibly-injured")
        {
            score += .05f;
        }

        return heardOpening ? score + .4f : score;
    }
}
