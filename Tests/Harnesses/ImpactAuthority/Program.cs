using System;
using System.Collections.Generic;
using BepInEx.Bootstrap;
using SAIN.Components;
using SAIN.SAINComponent.Classes;

// Each run gets the same one-time plugin discovery as a fresh game process.
var mode = args[0];
SAIN.SAINPlugin.LoadedPreset.GlobalSettings.CombatTacticsEnabled = mode != "off";
void Load(string guid, object instance) => Chainloader.PluginInfos.Add(guid, new PluginInfo { Instance = instance });
if (mode == "standalone") Load("com.chazut.comet", new BotComponent());
if (mode == "host" || mode == "client") Load("com.fika.core", new BotComponent());
if (mode == "unknown-fika") Load("com.fika.core", new object());
if (mode == "orbit" || mode == "throws") Load("com.chazut.orbit", new BotComponent());
if (mode == "missing-api") Load("com.chazut.orbit", new object());
if (mode == "questing") Load("com.danw.questingbots", new BotComponent());
Fika.Core.Main.Utils.FikaBackendUtils.IsServer = mode == "host";
Orbit.Api.OrbitTelemetry.Throw = mode == "throws";

if (mode == "orbit")
{
    foreach (var reason in new string[] { null, "", "loot threshold reached", "" })
    {
        Orbit.Api.OrbitTelemetry.Objective = new Orbit.Api.Objective { Status="Active", Category="Camp", ExtractReason=reason };
        Expect(TacticalIntegration.OrbitWantsExtraction("awake") == !string.IsNullOrEmpty(reason), "camp to extraction and back");
    }
    Orbit.Api.OrbitTelemetry.Objective=null;
    Expect(!TacticalIntegration.OrbitWantsExtraction("awake"), "objective disappeared");
}
else if(mode=="solo") Expect(!TacticalIntegration.OrbitWantsExtraction("awake"), "ORBIT absent");
Expect(TacticalIntegration.BindExtractReason(typeof(OlderObjectives))==null, "optional reason absent from older API");

var bot = new BotComponent { ProfileId = "awake", BotActive = true };
bool enabled = mode == "solo" || mode == "host" || mode == "orbit" || mode == "questing";
Expect(TacticalIntegration.Allows(bot) == enabled, "awake");
Expect(TacticalIntegration.HasNativeAuthority(bot) == (enabled || mode == "off"), "native handoff with independent tactics setting");
Expect(TacticalIntegration.CanRecordDeath(new EFT.Player()) == enabled, "authority over observed deaths");
Expect(TacticalIntegration.ProviderStatus == (mode == "standalone" ? "standalone" :
    mode is "throws" or "missing-api" or "unknown-fika" ? "integration-failed" : mode == "off" ? "off" : "native"), "reported integration capability");
bot.ProfileId = "sleeping";
Expect(TacticalIntegration.Allows(bot) == (mode == "solo" || mode == "host"), "sleeping");
Expect(TacticalIntegration.HasNativeAuthority(bot) == (mode is "solo" or "host" or "off"), "native handoff respects dormancy");
Orbit.Api.OrbitTelemetry.Throw = false;
if (mode == "throws") Expect(!TacticalIntegration.Allows(bot), "failed API");
bot.ProfileId = "awake";
bot.IsDead = true;
Expect(!TacticalIntegration.Allows(bot), "dead");
Expect(!TacticalIntegration.HasNativeAuthority(bot), "no native handoff after death");
bot.IsDead = false;
if (mode == "host")
{
    var fika = new Fika.TestPlayer { Downed = true };
    bot.Player = fika;
    bot.IsDead = true;
    Expect(TacticalIntegration.Read(bot) == TacticalIntegration.Availability.Downed, "downed precedes dead health");
    bot.IsDead = false;
    Expect(!TacticalIntegration.Allows(bot), "downed with living health");
    Expect(!TacticalIntegration.HasNativeAuthority(bot), "no native handoff while downed");
    Expect(!TacticalIntegration.CanRecordDeath(fika), "a downed player has not died");
    fika.Downed = false;
    Expect(TacticalIntegration.CanRecordDeath(fika), "host may record a later death");
    Expect(TacticalIntegration.Allows(bot), "revived");
}
if (mode == "solo")
{
    var session = new TacticalParticipation();
    foreach (var owner in new[] { "orbit", "combat", "questing", "combat", "sleep", "combat", "downed", "combat", "looting", "combat", "dead" })
    {
        var old = session.Owner;
        Expect(session.Change(owner, out var release) && release == (old == "combat"), "handoff " + owner);
        Expect(!session.Change(owner, out release) && !release, "duplicate " + owner);
    }
    Expect(!session.Change("combat", out _) && session.Generation == 5, "retired instance");
    var fresh = new TacticalParticipation();
    Expect(fresh.Change("combat", out _) && fresh.Generation == 1, "new instance");
    Expect(TacticalParticipation.OwnerFor(TacticalIntegration.Availability.Alive, "OrbitBrainLayer") == "orbit", "ORBIT layer");
    Expect(TacticalParticipation.OwnerFor(TacticalIntegration.Availability.Alive, "BotFollowerLayer") == "questing", "Questing Bots layer");
    Expect(TacticalParticipation.OwnerFor(TacticalIntegration.Availability.Alive, "Looting") == "looting", "Looting Bots layer");
    Expect(TacticalParticipation.OwnerFor(TacticalIntegration.Availability.Sleeping, "SAIN : Combat Layer") == "sleep", "ghost overrides combat");
}
bot.GameEnding = true;
Expect(!TacticalIntegration.Allows(bot), "ending");
Expect(!TacticalIntegration.HasNativeAuthority(bot), "no native handoff while ending");
bot.GameEnding = false;
bot.BotActive = false;
Expect(!TacticalIntegration.Allows(bot), "inactive");
Expect(!TacticalIntegration.HasNativeAuthority(bot), "no native handoff while inactive");
Expect(!TacticalIntegration.Allows(null), "missing bot");
void Expect(bool check, string state)
{
    if (!check) throw new Exception(mode + ": " + state);
}

namespace SAIN.Components
{
    internal sealed class BotComponent { public string ProfileId; public bool BotActive, IsDead, GameEnding; public object Player = new(); }
}
namespace EFT { public class Player { } }
namespace Fika { public class TestPlayer : EFT.Player { public bool Downed { get; set; } } }
namespace SAIN
{
    internal static class SAINPlugin { internal static TestPreset LoadedPreset = new(); }
    internal sealed class TestPreset { internal TestSettings GlobalSettings = new(); }
    internal sealed class TestSettings { internal bool CombatTacticsEnabled = true; }
    internal static class Logger { internal static void LogWarning(object message) => Console.WriteLine(message); }
}
namespace BepInEx.Bootstrap
{
    internal sealed class PluginInfo { public object Instance; }
    internal static class Chainloader { public static readonly Dictionary<string, PluginInfo> PluginInfos = new(); }
}
namespace Fika.Core.Main.Utils
{
    public static class FikaBackendUtils { public static bool IsServer { get; set; } }
}
internal static class OlderObjectives
{
    public sealed class OldObjective { public string Status = "Active", Category = "Camp"; }
    public static OldObjective GetBotObjective(string id) => new();
}
namespace Orbit.Api
{
    public sealed class Objective { public string Status, Category, ExtractReason; }
    public static class OrbitTelemetry
    {
        public static Objective Objective;
        public static Objective GetBotObjective(string id) => id=="awake" ? Objective : null;
        public static bool Throw;
        public static bool IsBotDormant(string profile) =>
            Throw ? throw new InvalidOperationException("test failure") : profile == "sleeping";
    }
}
namespace QuestingBots.Controllers
{
    public static class BotRegistrationManager { public static bool IsBotSleeping(string profile) => profile == "sleeping"; }
}
