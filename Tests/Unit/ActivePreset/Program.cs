using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.GlobalSettings;
using SAIN.Preset.Shared.Preset;
using SAINServerMod.Generators;
using SAINServerMod.Services;
using SAINServerMod.Utils;
using SPTarkov.Server.Core.Helpers.Server;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Utils;

static void Check(bool value, string message)
{
    if (!value)
    {
        throw new Exception(message);
    }
}

var files = new FileUtil();
var helper = new ModHelper(files, null!);
var store = new JsonFileStoreUtil(files);
var server = new SainServerConfigService(helper, store);
var customs = new PresetService(helper, store, null!);
var cloner = new SPTarkov.Server.Core.Utils.Cloners.FastCloner();
var bots = new BotTable { Types = [], Base = null!, Core = null! };
var generation = new PresetGenerationService(bots, customs, null!, cloner, null!);
var name = $"Snapshot-{Guid.NewGuid():N}";
var scratch = Directory.CreateTempSubdirectory("SAIN-ActivePreset-");
var tactics = new TacticalPresetService(new ConfigService(helper, null!) { ModPath = scratch.FullName });
var api = new ActivePresetService(server, customs, generation, tactics, cloner);

try
{
    Check(await api.GetActivePresetAsync() == null, "No preset at startup");
    var defaults = generation.GenerateDefaults().Single(p => p.Info.Name == "Default");
    server.Config.ForcedPresetName = "Default";
    server.Config.AllowClientEditing = false;
    var active = await api.GetActivePresetAsync() ?? throw new Exception("Default unavailable");
    var original = SAINJsonUtil.Serialize(defaults.ToBundle());
    Check(!active.Info.IsCustom && !active.Info.CanEditName, "Preserve built-in metadata");
    Check(active.Personalities.Count > 0 && active.GearStealthValues.Count > 0, "Complete preset");
    Check(active.BotSettings[ESainWildSpawnType.pmcUSEC].Settings.Count == 4, "All bot difficulties");
    active.Info.Name = name;
    active.Info.IsCustom = true;
    active.BotSettings.Remove(ESainWildSpawnType.pmcBEAR);
    active.GlobalSettings.General.BotsUseGrenades = false;
    active.BotSettings[ESainWildSpawnType.pmcUSEC].DifficultyModifier = 0.73f;
    var json = SAINJsonUtil.Serialize(active);
    await customs.SaveCustomAsync(name, json);
    server.Config.ForcedPresetName = name;
    tactics.Activate("Off", tactics.Read().Revision);
    var current = GlobalSettingsClass.Instance;
    var custom = await api.GetActivePresetAsync() ?? throw new Exception("Custom unavailable");
    Check(ReferenceEquals(current, GlobalSettingsClass.Instance), "Read preserves the global instance");
    Check(custom.Info.Name == name && !custom.GlobalSettings.General.BotsUseGrenades, "Changed selection");
    Check(!custom.GlobalSettings.CombatTacticsEnabled, "Tactics off");
    Check(custom.BotSettings[ESainWildSpawnType.pmcUSEC].DifficultyModifier == 0.73f, "Custom bot settings");
    custom.BotSettings[ESainWildSpawnType.pmcBEAR].Settings.Clear();
    custom.Personalities.Clear();
    custom.GearStealthValues.Clear();
    Check(SAINJsonUtil.Serialize(defaults.ToBundle()) == original, "No changes to default or fallback groups");
    Check(await customs.GetCustomAsync(name) == json, "No changes to disk");

    tactics.Activate("Normal", tactics.Read().Revision);
    active.GlobalSettings.General.BotsUseGrenades = true;
    await customs.SaveCustomAsync(name, SAINJsonUtil.Serialize(active));
    var refreshed = await api.GetActivePresetAsync() ?? throw new Exception("Updated preset unavailable");
    Check(refreshed.GlobalSettings.General.BotsUseGrenades, "Same-name edits are visible");
    Check(refreshed.GlobalSettings.General.TacticalDifficulty.PrefireChance == 45, "Updated tactics");
    Check(refreshed.Personalities.Count > 0 && refreshed.GearStealthValues.Count > 0, "No shared collections");
    server.Config.ForcedPresetName = name + "-missing";
    Check(await api.GetActivePresetAsync() == null, "Missing selection");

    if (args.Length == 1)
    {
        var installed = await File.ReadAllTextAsync(args[0]);
        await customs.SaveCustomAsync(name, installed);
        server.Config.ForcedPresetName = name;
        tactics.Activate("Hard", tactics.Read().Revision);
        var imported = await api.GetActivePresetAsync() ?? throw new Exception("Imported preset unavailable");
        Check(imported.GlobalSettings.General.TacticalDifficulty.PrefireChance == 60, "Imported preset and Hard");
        Check(await customs.GetCustomAsync(name) == installed, "Import remains intact");
        Console.WriteLine(
            $"{imported.Info.Name}, {imported.BotSettings.Count} roles, {imported.Personalities.Count} personalities, "
            + $"{imported.GearStealthValues.Count} gear groups."
        );
    }

    Console.WriteLine("Active preset checks passed.");
}
finally
{
    customs.DeleteCustom(name);
    scratch.Delete(recursive: true);
}
