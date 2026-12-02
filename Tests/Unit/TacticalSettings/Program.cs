using EFT;
using Newtonsoft.Json;
using SAIN;
using SAIN.Components;
using SAIN.Preset.Shared.GlobalSettings.Categories.General;
using SAIN.SAINComponent.Classes;

int checks = 0;
void Expect(bool actual, string label)
{
    checks++;
    if (!actual) throw new InvalidOperationException(label);
}

var legacy = JsonConvert.DeserializeObject<GeneralSettings>("""{"Doors":{"NoDoorAnimations":false}}""");
Expect(legacy.TacticsForPmcs && legacy.TacticsForAiPlayerScavs, "Old presets enable both COMET audiences");
Expect(!legacy.Doors.NoDoorAnimations && legacy.Doors.DoorTransitEnabled && legacy.Doors.NativeDoorEntry, "Existing and new door options");
Expect(legacy.Doors.DoorTransitAnticipation == 3 && legacy.Doors.DoorTransitSlowDistance == 1.5f
    && legacy.Doors.DoorTransitSpeedCap == 0.25f && legacy.Doors.DoorTransitBlockedLimit == 4, "COMET defaults");
var custom = JsonConvert.DeserializeObject<DoorSettings>(
    """{"DoorTransitEnabled":false,"NativeDoorEntry":false,"DoorTransitAnticipation":1,"DoorTransitSlowDistance":3,"DoorTransitSpeedCap":9,"DoorTransitBlockedLimit":0}""");
var saved = JsonConvert.DeserializeObject<DoorSettings>(JsonConvert.SerializeObject(custom));
Expect(!saved.DoorTransitEnabled && !saved.NativeDoorEntry && saved.DoorTransitSlowDistance == 1
    && saved.DoorTransitSpeedCap == 0.7f && saved.DoorTransitBlockedLimit == 2, "Saved switches, bounded import and round trip");
saved.DoorTransitSpeedCap = float.NaN;
saved.DoorTransitSlowDistance = float.PositiveInfinity;
saved.Update();
Expect(saved.DoorTransitSpeedCap == 0.25f && saved.DoorTransitSlowDistance == 1f, "Non-finite edit");

var settings = SAINPlugin.LoadedPreset.GlobalSettings.General;
var bot = new BotComponent();
foreach (bool pmcs in new[] { false, true })
foreach (bool scavPlayers in new[] { false, true })
{
    settings.TacticsForPmcs = pmcs;
    settings.TacticsForAiPlayerScavs = scavPlayers;
    foreach (var role in Enum.GetValues<WildSpawnType>())
    foreach (bool tagged in new[] { false, true })
    {
        bot.Info.Profile.WildSpawnType = role;
        bot.Info.Profile.IsPlayerScav = tagged;
        bool pmc = role is WildSpawnType.pmcUSEC or WildSpawnType.pmcBEAR;
        bool playerScav = role == WildSpawnType.assault && tagged;
        Expect(TacticalRoleScope.Supports(bot) == ((pmc && pmcs) || (playerScav && scavPlayers)), $"Tactics {role}/{tagged}");
        Expect(TacticalRoleScope.AllowsCustomRole(bot) == (pmc ? pmcs : !playerScav || scavPlayers), $"Registered role {role}/{tagged}");
    }
}
bot.Player.IsAI = false;
Expect(!TacticalRoleScope.Supports(bot) && !TacticalRoleScope.AllowsCustomRole(bot), "Human player");
Expect(!TacticalRoleScope.Supports(null) && !TacticalRoleScope.AllowsCustomRole(null), "Missing bot");
Console.WriteLine($"{checks} tactical setting and audience checks passed");

namespace EFT
{
    public enum WildSpawnType { pmcUSEC, pmcBEAR, assault, boss, pmcBot, follower, assaultGroup }
}
namespace SAIN.Components
{
    public class BotComponent { public Info Info = new(); public Player Player = new(); }
    public class Info { public BotProfile Profile = new(); }
    public class BotProfile { public WildSpawnType WildSpawnType; public bool IsPlayerScav; }
    public class Player { public bool IsAI = true; }
}
namespace SAIN
{
    public static class SAINPlugin { public static TestPreset LoadedPreset = new(); }
    public class TestPreset { public Globals GlobalSettings = new(); }
    public class Globals { public GeneralSettings General = new(); }
}
