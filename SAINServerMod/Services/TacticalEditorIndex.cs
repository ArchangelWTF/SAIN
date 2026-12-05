using SAIN.Preset.Shared.Tactics;

namespace SAINServerMod.Services;

public sealed record TacticalEditorItem(TacticalSetting Field,string Group,string Help,string SearchText);

public static class TacticalEditorIndex
{
    private static readonly Dictionary<string,(string Group,string Help)> Sections = new()
    {
        ["CoverTravel"]=("Cover and movement","Controls how a bot faces a remembered contact while travelling to cover."),
        ["TravelAim"]=("Cover and movement","Controls when a moving bot can lower its sights and when recent fire keeps them raised."),
        ["Cover"]=("Cover and movement","Keeps the last completed cover result available during the next search."),
        ["Doors"]=("Doors","Applies to the physical door, its moving leaf and bots waiting to pass."),
        ["DoorTactics"]=("Doors","Applies when a bot chooses or executes a plan at a doorway."),
        ["EncounterAngles"]=("Perception","Repeated sightings in the same position contribute to the remembered threat at that angle."),
        ["OpponentObservations"]=("Perception","The bot must personally observe its opponent before it can retain this information."),
        ["HeardOpportunities"]=("Perception","Controls which sounds can tell a bot that a nearby contact is occupied."),
        ["ThreatPriority"]=("Perception","Changes how a bot weighs known opponents when selecting its next target."),
        ["FloorHearing"]=("Hearing","Adjusts sound reach when the listener is at a different elevation from the source."),
        ["MovementSounds"]=("Hearing","Changes how far movement can be heard and how often the game reports it."),
        ["VisionSpeed"]=("Perception","Adjusts detection time for a nearby opponent who is already visible."),
        ["TacticalDevices"]=("Weapon handling","Controls when the bot may change a light or laser and when it checks the device again."),
        ["TacticalEnvironment"]=("Combat decisions","Controls which actions can run for the environment and contact the bot has observed."),
        ["TacticalFear"]=("Combat decisions","Adjusts how witnessed losses, injuries and other pressure affect a bot's combat choices."),
        ["TacticalMistakeChances"]=("Combat decisions","Sets the probability that this personality tries a less preferred eligible action."),
        ["TacticalLoadout"]=("Weapon handling","Controls preferred engagement ranges or how the bot uses the equipment it carries."),
        ["TacticalSearch"]=("Search","Controls the approach to a remembered contact and when a silent search ends."),
        ["TacticalDifficulty"]=("Difficulty tuning","Changing this value overrides the selected tactical difficulty for this profile."),
    };

    private static (string Group,string Help) Section(TacticalSetting field)
    {
        var path=field.Path.Split('.');
        string key=path[1];
        if (Sections.TryGetValue(key,out var section)) return section;
        if (path[0]=="Hearing") return ("Hearing","Controls when a sound creates interest, a glance or a search.");
        if (key.Contains("Gas")) return ("Gas exposure","Applies while sampling a supported gas volume or recovering after leaving it.");
        if (key.Contains("Grenade") || key.Contains("Throw") && key!="CoordinateSquadThrow" || key=="AllowOffensiveFlash" || key=="ExplosionContactRange")
            return ("Grenades","Controls how bots evaluate a throwable, its destination or the danger it creates.");
        if (key.Contains("Squad") || key=="WatchBuildingExits" || key=="CoverBusySquadmate")
            return ("Squad actions","Applies when squadmates can coordinate against a contact known to them.");
        if (key.Contains("Medical") || key.Contains("Surgery") || key.Contains("FirstAid"))
            return ("Medical care","Changes the conditions under which a bot begins, continues or protects medical treatment.");
        if (key.StartsWith("Sight") || key.Contains("LastSeen")) return ("Perception","Controls how long the bot keeps its last seen angle after losing sight.");
        if (key.StartsWith("TacticsFor")) return ("Bot roles","Controls which bots are eligible for the tactical decisions in this profile.");
        if (key.Contains("Cover") && !key.StartsWith("Visible") || key.Contains("Reposition") || key.Contains("Movement"))
            return ("Cover and movement","Applies to cover selection or recovery when the bot's movement stalls.");
        return ("Combat decisions","Changes how a bot chooses or continues an eligible action during an encounter.");
    }

    public static readonly TacticalEditorItem[] Items = TacticalCatalog.Settings.Select(field=>{
        var (group,context)=Section(field);
        string help=string.IsNullOrWhiteSpace(field.Description) ? Explain(field,context) : field.Description;
        string aliases=string.Join(" ",TacticalPresetImport.SourceNames[field.Path]);
        return new TacticalEditorItem(field,group,help,$"{field.Title} {field.Path} {aliases} {group} {help}");
    }).OrderBy(item=>item.Field.Title,StringComparer.OrdinalIgnoreCase).ToArray();

    private static string Explain(TacticalSetting field,string context)
    {
        string path=field.Path;
        if (path.StartsWith("General.Hidden") && path.EndsWith("Weight")) return "Higher values favor this option among the eligible actions after losing sight of a contact.";
        if (path.StartsWith("General.Visible") && path.EndsWith("Weight")) return "Higher values favor this option when the bot can see its opponent.";
        if (path.StartsWith("General.TacticalFear.Base.")) return "Starting fear level for this personality before applying events from the current encounter.";
        if (path.StartsWith("General.TacticalFear.Sensitivity.")) return "Scales how much the current encounter changes fear for this personality.";
        return path switch
        {
            "General.SightCloseDistance" => "Contacts inside this distance use the close-range sight-loss duration.",
            "General.SightCloseDuration" => "How long a bot keeps its previous decision after losing sight of a close opponent.",
            "General.SightMediumDuration" => "How long a bot keeps its previous decision between the close and maximum distances.",
            "General.SightMaxDistance" => "Beyond this range, losing sight releases the previous visible-contact decision immediately.",
            "General.GrenadeJudgmentChance" => "Starting probability for an eligible throw, before situational bonuses and penalties.",
            "General.SquadAssaultWeakness" => "Raising this threshold requires stronger evidence of weakness before two squadmates can advance together.",
            "General.GasExposureRamp" => "Seconds inside the cloud needed to reach full exposure.",
            "General.GasExposureRecovery" => "Controls how quickly accumulated exposure fades after the bot leaves the cloud.",
            "General.GasSampleInterval" => "A longer interval checks the bot's position against gas clouds less often.",
            "General.GasCoughInterval" => "Minimum spacing between gas-related coughs from the same bot.",
            "General.TacticsForPmcs" => "Enables the tactical profile for USEC and BEAR PMCs.",
            "General.TacticsForAiPlayerScavs" => "Enables the tactical profile for AI-controlled player scavs.",
            "General.TacticalMistakeMultiplier" => "Multiplies the personality's mistake probability. Zero removes these occasional choices.",
            "General.VisibleCoverMemory" => "Time for which the bot remembers its cover choice during a visible encounter.",
            _ => context,
        };
    }

    public static IEnumerable<TacticalEditorItem> Find(string group,string text,string view,TacticalProfile draft)
    {
        text=text.Trim();
        return Items.Where(item=>(group.Length==0 || item.Group==group) &&
            (view!="switches" || item.Field.IsBoolean) && (view!="overrides" || draft.Values.ContainsKey(item.Field.Path)) &&
            (text.Length==0 || item.SearchText.Contains(text,StringComparison.OrdinalIgnoreCase)));
    }
}
