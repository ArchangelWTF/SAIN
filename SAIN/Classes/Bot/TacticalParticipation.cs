namespace SAIN.SAINComponent.Classes;

internal sealed class TacticalParticipation
{
    internal string Owner { get; private set; }
    internal int Generation { get; private set; }

    private bool _terminal;

    internal bool Change(string next, out bool release)
    {
        release = false;
        if (_terminal || next == Owner)
        {
            return false;
        }

        release = Owner == "combat";
        if (next == "combat")
        {
            Generation++;
        }

        Owner = next;
        _terminal = next is "dead" or "removed" or "ending";
        return true;
    }

    internal static string OwnerFor(TacticalIntegration.Availability state, string layer)
    {
        if (state != TacticalIntegration.Availability.Alive)
        {
            return state switch
            {
                TacticalIntegration.Availability.Downed => "downed",
                TacticalIntegration.Availability.Dead => "dead",
                TacticalIntegration.Availability.Sleeping => "sleep",
                TacticalIntegration.Availability.Ending => "ending",
                TacticalIntegration.Availability.ExternalAuthority => "external",
                _ => "inactive",
            };
        }

        return layer switch
        {
            "SAIN : Combat Layer" or "SAIN : Squad Layer" => "combat",
            "OrbitBrainLayer" => "orbit",
            "Sleeping" => "sleep",
            "BotObjectiveLayer" or "BotFollowerLayer" or "BotFollowerRegroupLayer" => "questing",
            "Looting" => "looting",
            "SAIN : Extract" => "extraction",
            _ when layer != null
                    && (
                        layer.StartsWith("SAIN : Avoid", System.StringComparison.Ordinal)
                        || layer.StartsWith("SAIN : Flash", System.StringComparison.Ordinal)
                    ) => "combat",
            _ => "other",
        };
    }
}
