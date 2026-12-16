namespace SAIN.SAINComponent.Classes.Tactics;

internal static class SquadApproachEnd
{
    internal static string ForContact(bool enabled, string expected, string current, bool visible)
    {
        if (!enabled)
        {
            return "disabled";
        }

        if (current == null || current != expected)
        {
            return "goalEnemyChanged";
        }

        return visible ? "enemySpotted" : null;
    }
}
