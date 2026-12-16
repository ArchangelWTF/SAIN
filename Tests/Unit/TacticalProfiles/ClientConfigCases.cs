using System.Text.Json;
using SAIN.Preset.Server;
using SAIN.Preset.Shared.Tactics;

internal static class ClientConfigCases
{
    internal static void Run()
    {
        static string Config(string name, bool canEdit, TacticalProfile tactics, bool humanOnly = false) =>
            JsonSerializer.Serialize(new { ForcedPresetName = name, EditingAllowed = canEdit, Tactics = tactics, HumanOpponentsOnly = humanOnly });

        SPT.Common.Http.RequestHandler.Reply = Config("Twitch Players", true, TacticalCatalog.BuiltIn("Hard"), true);
        ServerConfigClient.Fetch();
        var hard = ServerConfigClient.Tactics;
        if (!ServerConfigClient.HumanOpponentsOnly || hard?.Name != "Hard" || ServerConfigClient.ForcedPresetName != "Twitch Players")
            throw new Exception("Clean install did not load the server's base and tactical preset");
        var invalid = hard.Copy();
        invalid.Version = 999;
        foreach (var reply in new[] { Config("Unrelated", false, invalid), "{", "null", "" })
        {
            SPT.Common.Http.RequestHandler.Reply = reply;
            ServerConfigClient.Fetch();
            if (ServerConfigClient.ForcedPresetName != "Twitch Players" || !ServerConfigClient.EditingAllowed ||
                !ServerConfigClient.HumanOpponentsOnly || !ReferenceEquals(hard, ServerConfigClient.Tactics))
                throw new Exception("Invalid response partially changed the active server settings");
        }
        SPT.Common.Http.RequestHandler.Reply = Config("Twitch Players", false, TacticalCatalog.BuiltIn("Normal"));
        ServerConfigClient.Fetch();
        if (ServerConfigClient.Tactics.Name != "Normal" || ServerConfigClient.ForcedPresetName != "Twitch Players" ||
            ServerConfigClient.EditingAllowed || ServerConfigClient.HumanOpponentsOnly)
            throw new Exception("The next valid response did not replace the previous snapshot");
        Console.WriteLine("Server snapshot: Hard, four invalid responses and recovery to Normal passed.");
    }
}

namespace SPT.Common.Http
{
    internal static class RequestHandler
    {
        internal static string Reply = "";
        internal static string GetJson(string path) => path == "/sain/config" ? Reply : throw new Exception(path);
    }
}

namespace SPT.Common.Utils
{
    internal static class Json
    {
        internal static T? Deserialize<T>(string text) =>
            JsonSerializer.Deserialize<T>(text, new JsonSerializerOptions { IncludeFields = true });
    }
}

namespace SAIN
{
    internal static class Logger
    {
        internal static void LogInfo(string text) { }
        internal static void LogError(string text) { }
    }
}
