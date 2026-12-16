using SAIN.Preset.Shared.Tactics;

namespace SAINServerMod.Services;

public sealed record TacticalEditorItem(TacticalSetting Field, string Group, string Help, string SearchText);

public static class TacticalEditorIndex
{
    private static readonly Dictionary<string, string> _sections = new()
    {
        ["CoverTravel"] = "Cover and movement",
        ["TravelAim"] = "Cover and movement",
        ["Cover"] = "Cover and movement",
        ["Doors"] = "Doors",
        ["DoorTactics"] = "Doors",
        ["EncounterAngles"] = "Perception",
        ["OpponentObservations"] = "Perception",
        ["HeardOpportunities"] = "Perception",
        ["ThreatPriority"] = "Perception",
        ["FloorHearing"] = "Hearing",
        ["MovementSounds"] = "Hearing",
        ["VisionSpeed"] = "Perception",
        ["TacticalDevices"] = "Weapon handling",
        ["TacticalEnvironment"] = "Combat decisions",
        ["TacticalFear"] = "Combat decisions",
        ["TacticalMistakeChances"] = "Combat decisions",
        ["TacticalLoadout"] = "Weapon handling",
        ["TacticalSearch"] = "Search",
        ["TacticalDifficulty"] = "Difficulty tuning",
    };

    private static string Section(TacticalSetting field)
    {
        var path = field.Path.Split('.');
        string key = path[1];
        if (_sections.TryGetValue(key, out var section))
        {
            return section;
        }

        if (path[0] == "Hearing")
        {
            return "Hearing";
        }

        if (key.Contains("Gas"))
        {
            return "Gas exposure";
        }

        if (
            key.Contains("Grenade")
            || key.Contains("Throw") && key != "CoordinateSquadThrow"
            || key == "AllowOffensiveFlash"
            || key == "ExplosionContactRange"
        )
        {
            return "Grenades";
        }

        if (key.Contains("Squad") || key == "WatchBuildingExits" || key == "CoverBusySquadmate")
        {
            return "Squad actions";
        }

        if (key.Contains("Medical") || key.Contains("Surgery") || key.Contains("FirstAid"))
        {
            return "Medical care";
        }

        if (key.StartsWith("Sight") || key.Contains("LastSeen"))
        {
            return "Perception";
        }

        if (key.StartsWith("TacticsFor"))
        {
            return "Bot roles";
        }

        if (key.Contains("Cover") && !key.StartsWith("Visible") || key.Contains("Reposition") || key.Contains("Movement"))
        {
            return "Cover and movement";
        }

        return "Combat decisions";
    }

    public static readonly TacticalEditorItem[] Items = TacticalCatalog
        .Settings.Select(field =>
        {
            string group = Section(field);
            string help = field.Description;
            string aliases = string.Join(" ", TacticalPresetImport.SourceNames[field.Path]);
            return new TacticalEditorItem(field, group, help, $"{field.Title} {field.Path} {aliases} {group} {help}");
        })
        .OrderBy(item => item.Field.Title, StringComparer.OrdinalIgnoreCase)
        .ToArray();

    public static IEnumerable<TacticalEditorItem> Find(string group, string text, string view, TacticalProfile draft)
    {
        return TacticalEditorLayout.Find(group, text, view, draft).SelectMany(b => b.Entries).Select(e => e.Item);
    }
}
