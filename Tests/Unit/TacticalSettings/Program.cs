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
var legacyDoor = legacy.DoorTactics;
Expect(legacyDoor.ThirdPartySoundAge == 3 && legacyDoor.ThirdPartySoundDistance == 25
    && legacyDoor.CloseGunfireAge == 2 && legacyDoor.CloseGunfireDistance == 12 && legacyDoor.ResumeWindow == 90,
    "Existing presets inherit COMET's third-party hearing settings");
var interruption = JsonConvert.DeserializeObject<DoorTacticSettings>(
    """{"ThirdPartySoundDistance":0,"ThirdPartySoundAge":1.5,"CloseGunfireAge":0.5,"ResumeWindow":2}""");
var savedInterruption = JsonConvert.DeserializeObject<DoorTacticSettings>(JsonConvert.SerializeObject(interruption));
Expect(savedInterruption.ThirdPartySoundDistance == 0 && savedInterruption.ThirdPartySoundAge == 1.5f
    && savedInterruption.CloseGunfireAge == .5f && savedInterruption.ResumeWindow == 2, "Custom interruption options round-trip");
Expect(legacyDoor.ReservationsEnabled && legacyDoor.ReservationDuration == 150f &&
    legacyDoor.ReservationRenewInterval == .5f && legacyDoor.ReservationBusyRetry == 2f, "Legacy reservation defaults");
var customDoor = JsonConvert.DeserializeObject<DoorTacticSettings>(
    """{"ReservationsEnabled":false,"ReservationRenewInterval":0.75,"ReservationBusyRetry":3.5}""");
var savedDoor = JsonConvert.DeserializeObject<DoorTacticSettings>(JsonConvert.SerializeObject(customDoor));
Expect(!savedDoor.ReservationsEnabled && savedDoor.ReservationRenewInterval == .75f &&
    savedDoor.ReservationBusyRetry == 3.5f, "Custom reservation settings round-trip");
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
// A target's faction is independent of the actor gate, including while watching a boss or a human.
foreach (var targetRole in Enum.GetValues<WildSpawnType>())
{
    var target = new BotComponent(); target.Info.Profile.WildSpawnType=targetRole;
    foreach (bool targetIsAi in new[]{false,true})
    {
        target.Player.IsAI=targetIsAi;
        bot.Info.Profile.WildSpawnType=WildSpawnType.pmcBEAR;
        bot.Player.IsAI=true; settings.TacticsForPmcs=true;
        bool canAct = TacticalRoleScope.Supports(target);
        bool targetPmc = targetRole is WildSpawnType.pmcUSEC or WildSpawnType.pmcBEAR;
        Expect(canAct == (targetIsAi && targetPmc), $"Unmarked target actor gate for {targetRole}/{targetIsAi}");
        Expect(TacticalRoleScope.Supports(bot), $"PMC actor retains eligibility for {targetRole}/{targetIsAi}");
    }
}
bot.Player.IsAI = false;
Expect(!TacticalRoleScope.Supports(bot) && !TacticalRoleScope.AllowsCustomRole(bot), "Human player");
Expect(!TacticalRoleScope.Supports(null) && !TacticalRoleScope.AllowsCustomRole(null), "Missing bot");
bot.Player.IsAI = true;
bot.Info.Profile.WildSpawnType = WildSpawnType.pmcUSEC;
settings.TacticsForPmcs = true;
Expect(TacticalRoleScope.OwnsNativeCorrections(bot), "native owner");
TacticalIntegration.Enabled = false;
foreach (var role in Enum.GetValues<WildSpawnType>())
{
    bot.Info.Profile.WildSpawnType = role;
    Expect(!TacticalRoleScope.Supports(bot) && !TacticalRoleScope.AllowsCustomRole(bot) && !TacticalRoleScope.OwnsNativeCorrections(bot), $"Off excludes {role}");
}
TacticalIntegration.Enabled = true;
bot.Info.Profile.WildSpawnType = WildSpawnType.pmcUSEC;
bot.GameEnding=true;
Expect(!TacticalRoleScope.OwnsNativeCorrections(bot), "world teardown");
bot.GameEnding=false;
bot.LocalOwner=false;
Expect(!TacticalRoleScope.OwnsNativeCorrections(bot), "external provider owns the bot");
Console.WriteLine($"{checks} tactical setting and audience checks passed");

namespace EFT
{
    public enum WildSpawnType { pmcUSEC, pmcBEAR, assault, boss, pmcBot, follower, assaultGroup }
}
namespace SAIN.Components
{
    public class BotComponent { public Info Info = new(); public Player Player = new(); public bool BotActive=true, LocalOwner=true, GameEnding; }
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
namespace SAIN.SAINComponent.Classes
{
    internal static class TacticalIntegration
    {
        internal static bool Enabled = true;
        internal static bool Allows(SAIN.Components.BotComponent bot) => bot.LocalOwner;
    }
}
