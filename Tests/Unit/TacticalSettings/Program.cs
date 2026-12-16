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
Expect(legacy.QuietLogging && legacy.LogLevel == DiagnosticLogLevel.Warnings, "A previous preset gets quiet defaults");
var global = SAIN.Preset.Shared.GlobalSettings.GlobalSettingsClass.CreateDetached();
Expect(global.General.LogLevel == DiagnosticLogLevel.Warnings, "New presets default to warnings and errors");
global.General.QuietLogging = false;
global.General.LogLevel = DiagnosticLogLevel.Info;
var writtenSettings = JsonConvert.SerializeObject(global);
var restoredSettings = JsonConvert.DeserializeObject<SAIN.Preset.Shared.GlobalSettings.GlobalSettingsClass>(writtenSettings);
Expect(!restoredSettings.General.QuietLogging && restoredSettings.General.LogLevel == DiagnosticLogLevel.Info,
    "The runtime configuration snapshot round-trips quiet and verbosity");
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
settings.AILimit.LimitAIvsAIGlobal = false;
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
Expect(!TacticalRoleScope.HumanOpponentsOnly, "unrestricted target scope by default");
var human = new Player { IsAI = false };
var ai = new Player { IsAI = true };
SAIN.Preset.Server.ServerConfigClient.HumanOpponentsOnly = true;
Expect(!TacticalRoleScope.Supports(bot), "idle bots skip combat tactics");
Expect(TacticalRoleScope.Supports(bot, human) && !TacticalRoleScope.Supports(bot, ai), "sight or hearing before a goal is selected");
foreach (var opponent in new[] { human, ai, human })
{
    bot.EnemyController.GoalEnemy = new Contact { EnemyPlayer = opponent };
    Expect(TacticalRoleScope.Supports(bot) == !opponent.IsAI, "current opponent changes without a new bot");
    Expect(TacticalRoleScope.OwnsNativeCorrections(bot) == !opponent.IsAI, "native tactical work follows the current fight");
    Expect(!TacticalRoleScope.Supports(bot, ai) && TacticalRoleScope.Supports(bot, human), "mixed contacts use the actual sensor target");
}
bot.Info.Profile.WildSpawnType = WildSpawnType.assault;
bot.Info.Profile.IsPlayerScav = true;
settings.TacticsForAiPlayerScavs = true;
Expect(TacticalRoleScope.Supports(bot, human) && !TacticalRoleScope.Supports(bot, ai), "AI player scav is an eligible actor");
settings.TacticsForAiPlayerScavs = false;
Expect(!TacticalRoleScope.Supports(bot, human), "opponent filter respects actor exclusions");
bot.Info.Profile.WildSpawnType = WildSpawnType.pmcUSEC;
bot.EnemyController.GoalEnemy = null;
Expect(!TacticalRoleScope.Supports(bot), "lost contact");
SAIN.Preset.Server.ServerConfigClient.HumanOpponentsOnly = false;
Expect(TacticalRoleScope.Supports(bot, ai) && TacticalRoleScope.Supports(bot), "disabling restriction restores ordinary scope");
TacticalDistanceCases.Verify(Expect, bot, human, ai);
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

namespace SAIN.Preset.Server
{
    internal static class ServerConfigClient { public static bool HumanOpponentsOnly; }
}
namespace EFT
{
    public interface IPlayer { bool IsAI { get; } }
    public enum WildSpawnType { pmcUSEC, pmcBEAR, assault, boss, pmcBot, follower, assaultGroup }
}
namespace SAIN.Components
{
    public class BotComponent {
        public SAINAILimit AILimit { get; }
        public float Position;
        public int Leaves;
        public BotComponent() => AILimit = new(this);
        public void LeaveTacticalContact() => Leaves++;
        public EnemyController EnemyController = new(); public Info Info = new(); public Player Player = new(); public bool BotActive=true, LocalOwner=true, GameEnding; }
    public class Info { public BotProfile Profile = new(); }
    public class BotProfile { public WildSpawnType WildSpawnType; public bool IsPlayerScav; }
    public class EnemyController { public bool ActiveHumanEnemy; public Contact GoalEnemy; }
    public class Contact { public EFT.IPlayer EnemyPlayer; }
    public class Player : EFT.IPlayer { public bool IsAI { get; set; } = true; }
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
