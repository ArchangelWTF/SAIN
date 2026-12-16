using System.Globalization;
using System.Text.Json;
using SAIN.Preset.Shared.Tactics;

namespace SAINServerMod.Services;

public sealed record TacticalImport(TacticalProfile Profile)
{
    public List<string> Unmapped
    {
        get { return Profile.LegacyValues.Select(pair => pair.Key + " = " + pair.Value).ToList(); }
    }
}

public static class TacticalPresetImport
{
    private const string DoorPrefix = "General.DoorTactics.";
    private static readonly Dictionary<string, string> _doorAdmission = new()
    {
        ["GigaChad"] = "GigaChadChance",
        ["Chad"] = "ChadChance",
        ["Rat"] = "RatChance",
        ["SnappingTurtle"] = "SnappingTurtleChance",
        ["Normal"] = "RoomClearNormalChance",
        ["Wreckless"] = "RoomClearWrecklessChance",
    };
    private static readonly Dictionary<string, string> _legacy = new(StringComparer.Ordinal)
    {
        ["EnablePmcs"] = "General.TacticsForPmcs",
        ["EnableAiPlayerScavs"] = "General.TacticsForAiPlayerScavs",
        ["DoorTransit.Enabled"] = "General.Doors.DoorTransitEnabled",
        ["DoorTransit.Anticipation"] = "General.Doors.DoorTransitAnticipation",
        ["DoorTransit.SlowDistance"] = "General.Doors.DoorTransitSlowDistance",
        ["DoorTransit.SpeedCap"] = "General.Doors.DoorTransitSpeedCap",
        ["DoorTransit.BlockedLimit"] = "General.Doors.DoorTransitBlockedLimit",
        ["DoorEntry.Enabled"] = "General.Doors.NativeDoorEntry",
        ["IncomingFireCover.Enabled"] = "General.Cover.TakeCoverOnDistantHit",
        ["IncomingFireCover.MinimumDistance"] = "General.Cover.DistantHitMinimumDistance",
        ["ImpactReaction.Enabled"] = "Mind.CustomRoleInjuryReports",
        ["ContactLifetime"] = "Mind.TacticalContactLifetime",
        ["GrenadeJudgment.Enabled"] = "General.JudgeOffensiveGrenades",
        ["GrenadeJudgment.BaseChance"] = "General.GrenadeJudgmentChance",
        ["SquadStorm.Enabled"] = "General.CoordinateSquadAssault",
        ["DoorSearchClear.Chance"] = DoorPrefix + "SearchRoomClearChance",
        ["DoorRoomClear.RoomClearChance"] = DoorPrefix + "RoomClearChance",
        ["DoorJumpPeek.GigaChadPeekChance"] = DoorPrefix + "GigaChadPeekChance",
    };

    static TacticalPresetImport()
    {
        foreach (var pair in _doorAdmission)
        {
            _legacy.Add("DoorJumpPeek.Chances." + pair.Key, DoorPrefix + pair.Value);
        }

        foreach (var field in TacticalCatalog.Settings)
        {
            if (field.LegacyPath != null)
            {
                _legacy.Add(field.LegacyPath, field.Path);
            }
        }

        SourceNames = _legacy.ToLookup(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal);
    }

    public static ILookup<string, string> SourceNames { get; }

    public static TacticalImport Preview(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("A profile must be a JSON object.");
        }

        string? text(JsonElement doc, string field)
        {
            return doc.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        }

        var format = text(root, "Format");
        if (format != null && (!root.TryGetProperty("Version", out var version) || !version.TryGetInt32(out int n) || n != 1))
        {
            throw new InvalidDataException("Unsupported profile version.");
        }

        if (format == "SAIN.Tactics")
        {
            if (
                text(root, "Base") == null
                || text(root, "Name") == null
                || !root.TryGetProperty("Values", out var values)
                || values.ValueKind != JsonValueKind.Object
            )
            {
                throw new InvalidDataException("Missing profile name, base, or values.");
            }

            var profile = root.Deserialize<TacticalProfile>()!;
            TacticalCatalog.Validate(profile);
            return new(profile);
        }

        bool wrapped = format == "COMET preset";
        if (!wrapped && (format != null || !root.TryGetProperty("EnablePmcs", out _) || !root.TryGetProperty("DoorTransit", out _)))
        {
            throw new InvalidDataException("Expected a SAIN tactical profile, COMET preset v1, or COMET configuration.");
        }

        var settings = wrapped ? root.GetProperty("Settings") : root;
        if (settings.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("Invalid COMET settings.");
        }

        var result = TacticalCatalog.BuiltIn(text(settings, "DifficultyPreset") ?? "Hard");
        result.Name = wrapped ? text(root, "Name") ?? throw new InvalidDataException("Missing COMET preset name.") : "Imported COMET";
        ReadValues(settings, "");
        if (_doorAdmission.Values.Any(field => result.Values.ContainsKey(DoorPrefix + field)))
        {
            ImportAbsoluteDoorChances(result);
        }

        TacticalCatalog.Validate(result);
        return new(result);

        void ReadValues(JsonElement element, string prefix)
        {
            foreach (var pair in element.EnumerateObject())
            {
                string path = prefix + pair.Name;
                if (_legacy.TryGetValue(path, out var dest))
                {
                    if (pair.Value.ValueKind is not (JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False))
                    {
                        throw new InvalidDataException("Invalid COMET setting: " + path);
                    }

                    result.Values.Add(dest, pair.Value.GetRawText());
                }
                else if (pair.Value.ValueKind == JsonValueKind.Object && pair.Value.EnumerateObject().Any())
                {
                    ReadValues(pair.Value, path + ".");
                }
                else if (path != "DifficultyPreset")
                {
                    result.LegacyValues.Add(path, pair.Value.GetRawText());
                }
            }
        }
    }

    // COMET stores final percentages. A partial import must retain the effective
    // difficulty of every omitted personality when switching the multiplier to one.
    private static void ImportAbsoluteDoorChances(TacticalProfile profile)
    {
        var fields = TacticalCatalog.Settings.ToDictionary(field => field.Path);
        string multiplier = DoorPrefix + "ChanceMultiplier";
        var culture = CultureInfo.InvariantCulture;
        decimal scale = decimal.Parse(TacticalCatalog.DefaultValue(profile.Base, fields[multiplier]), culture);
        foreach (var name in _doorAdmission.Values)
        {
            string path = DoorPrefix + name;
            if (!profile.Values.ContainsKey(path))
            {
                profile.Values[path] = (decimal.Parse(fields[path].HardValue, culture) * scale).ToString(culture);
            }
        }

        profile.Values[multiplier] = "1";
    }
}
