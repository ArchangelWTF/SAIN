using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using SAIN.Preset.Shared.GlobalSettings;
using SAIN.Preset.Shared.Preset;
using SAIN.Preset.Shared.Tactics;
using SAINServerMod.Generators;
using SAINServerMod.Utils;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Utils.Cloners;

namespace SAINServerMod.Services;

/// <summary>Read the selected preset after OnLoadOrder.PostLoad + 6, or on demand after startup.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class ActivePresetService(
    SainServerConfigService server,
    PresetService customs,
    PresetGenerationService generation,
    TacticalPresetService tactics,
    ICloner cloner
)
{
    // Reading a custom preset must not replace GlobalSettingsClass.Instance.
    private static readonly JsonSerializerOptions SnapshotJson = new(SAINJsonUtil.Indented)
    {
        TypeInfoResolver = SAINJsonUtil.Indented.TypeInfoResolver!.WithAddedModifier(type =>
        {
            if (type.Type == typeof(GlobalSettingsClass))
            {
                type.CreateObject = GlobalSettingsClass.CreateDetached;
            }
        }),
    };

    /// <summary>
    /// Returns an independent copy with registered bot types and the current Combat Tactics settings applied.
    /// Returns null if the server has no resolved selection. Call again to pick up WebUI changes.
    /// </summary>
    public async Task<SAINPresetBundle?> GetActivePresetAsync()
    {
        var name = server.Config.ForcedPresetName;
        if (string.IsNullOrWhiteSpace(name) || generation.Presets.Count == 0)
        {
            return null;
        }

        // Match the client's selection order. A custom preset can share a name with a built-in one.
        SAINPresetBundle? source;
        var json = await customs.GetCustomAsync(name);
        if (!string.IsNullOrWhiteSpace(json))
        {
            var custom = JsonSerializer.Deserialize<SAINPresetBundle>(json, SnapshotJson);
            if (custom?.Info == null || custom.GlobalSettings == null || custom.BotSettings == null)
            {
                return null;
            }

            source = generation.ComposeCustom(custom);
        }
        else
        {
            source = generation.Presets.FirstOrDefault(p => p.Info.Name == name)?.ToBundle();
        }

        // ComposeCustom can share fallback bot groups with the generated defaults.
        var snapshot = cloner.Clone(source);
        if (snapshot != null)
        {
            TacticalCatalog.Apply(tactics.Active(), snapshot.GlobalSettings);
        }

        return snapshot;
    }
}
