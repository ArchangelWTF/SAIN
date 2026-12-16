namespace Handoff;

partial class Api
{
    internal static void Verify()
    {
        var config = SAINPlugin.LoadedPreset.GlobalSettings.General;
        for (int mask = 0; mask < 8; mask++)
        {
            config.TacticalEnvironment.AvoidConflicts = (mask & 1) != 0;
            config.UseTacticalFirstAid = (mask & 2) != 0;
            config.RecoverAfterContact = (mask & 4) != 0;
            int expected = (mask & 4) != 0 ? mask | 2 : mask;
            if (GetPatrolHandoffCapabilities("owner") != expected) throw new Exception($"Switch combination {mask}");
        }
        foreach (var state in new[] { "other", "ghost", "replica", "excluded" })
            if (GetPatrolHandoffCapabilities(state) != 0) throw new Exception(state);
        if (GetPatrolHandoffCapabilities("owner") != 7) throw new Exception("Waking bot");
        BotManagerComponent.Instance = null;
        if (GetPatrolHandoffCapabilities("owner") != 0) throw new Exception("Between raids");
        Console.WriteLine("C23: native preset switches, actor authority, role exclusion and world boundary passed.");
    }
}
class Settings
{
    internal Settings GlobalSettings => this;
    internal Settings General => this;
    internal Settings TacticalEnvironment => this;
    internal bool AvoidConflicts, UseTacticalFirstAid, RecoverAfterContact;
}
static class SAINPlugin
{
    internal static bool NativeStartupComplete => true;
    internal static Settings LoadedPreset = new();
}
class BotManagerComponent
{
    internal static BotManagerComponent Instance = new();
    internal object BotSpawnController => this;
}
static class SAINEnableClass
{
    internal static bool GetSAIN(string id, out string bot) { bot = id; return id != "other"; }
}
static class TacticalRoleScope { internal static bool Supports(string bot) => bot != "excluded"; }
static class TacticalIntegration { internal static bool Allows(string bot) => bot == "owner"; }
