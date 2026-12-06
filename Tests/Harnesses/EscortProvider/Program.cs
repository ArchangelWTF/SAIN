using BepInEx.Bootstrap;
using EFT;
using MoreBotsAPI.Components;
using SAIN.Components;
using SAIN.SAINComponent.Classes.Decision;

const string id = "com.morebotsapi.tacticaltoaster";
var firstWorld = GameWorldComponent.Instance = new();
var actor = new Player();
void Check(ContactFaction expected)
{
    if (CombatEscortIdentities.IdentityOf(actor).Faction != expected)
        throw new Exception($"Incorrect identity, expected {expected}");
}
PluginInfo Plugin(string faction)
{
    var provider = new BepInEx.BaseUnityPlugin();
    provider.Manager.WildSpawnTypeFactionDict[WildSpawnType.custom] = [faction];
    return new PluginInfo { Instance = provider };
}
Check(ContactFaction.None);
var old = Chainloader.PluginInfos[id] = Plugin("RUAF");
Check(ContactFaction.RUAF);
Check(ContactFaction.RUAF);
if (old.Instance.Lookups != 1) throw new Exception("Repeated lookup for same player");
var current = Chainloader.PluginInfos[id] = Plugin("UNTAR");
Check(ContactFaction.UNTAR);
GameWorldComponent.Instance = new();
current.Instance.Manager.WildSpawnTypeFactionDict[WildSpawnType.custom] = ["Combine"];
Check(ContactFaction.Combine);
CombatEscortIdentities.ClearWorld(firstWorld);
Check(ContactFaction.Combine);
if (current.Instance.Lookups != 2) throw new Exception("Stale disposal affected new world");
CombatEscortIdentities.ClearWorld(GameWorldComponent.Instance);
current.Instance.Manager.WildSpawnTypeFactionDict[WildSpawnType.custom] = ["ISB"];
Check(ContactFaction.ISB);
Chainloader.PluginInfos.Clear();
Check(ContactFaction.None);
Console.WriteLine("C32: absent, late discovery, cache, provider replacement, two worlds, stale disposal, removal passed.");

namespace BepInEx { public class BaseUnityPlugin {
    public readonly FactionManager Manager = new(); public int Lookups;
    public object GetComponent(Type type) { Lookups++; return type == typeof(FactionManager) ? Manager : null; }
} }
namespace BepInEx.Bootstrap {
    public class PluginInfo { public BepInEx.BaseUnityPlugin Instance; }
    public static class Chainloader { public static Dictionary<string,PluginInfo> PluginInfos = new(); }
}
namespace EFT {
    public enum WildSpawnType { custom }
    public class Player { public Profile Profile = new(); }
    public class Profile { public Info Info = new(); }
    public class Info { public Settings Settings = new(); }
    public class Settings { public WildSpawnType Role; }
}
namespace MoreBotsAPI.Components { public class FactionManager {
    public Dictionary<WildSpawnType,List<string>> WildSpawnTypeFactionDict = new();
} }
namespace SAIN.Preset {
    public static class BotTypeDefinitions { public static Dictionary<WildSpawnType,Definition> BotTypes = new(); }
    public class Definition { public string Section; }
}
namespace SAIN.Components { public class GameWorldComponent { public static GameWorldComponent Instance; } }
// The role assessment in the same source file also refers to the score clamp.
namespace SAIN.SAINComponent.Classes.Decision { static class CombatUtilityScores {
    internal static double Unit(double value) => Math.Clamp(value, 0, 1);
} }
