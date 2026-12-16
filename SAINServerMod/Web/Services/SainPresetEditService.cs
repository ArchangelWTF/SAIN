using System.Text.Json;
using SAIN.Preset.Shared.Models.WS;
using SAIN.Preset.Shared.Preset;
using SAINServerMod.Generators;
using SAINServerMod.Models.Preset;
using SAINServerMod.Services;
using SAINServerMod.Utils;
using SAINServerMod.Ws;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;

namespace SAINServerMod.Web.Services;

public sealed record PresetListItem(string Name, string? Description, bool IsCustom, string? BaseDifficulty, bool Disabled = false);

/// <summary>A preset opened for editing, plus whether saving it will create a brand-new custom preset.</summary>
public sealed record OpenedPreset(SAINPresetBundle Bundle, bool IsNewCustom, string? OriginalName);

[Injectable(InjectionType.Singleton, TypePriority = OnLoadOrder.PostLoad + 6)]
public sealed class SainPresetEditService(
    PresetService presetService,
    PresetGenerationService presetGeneration,
    SAINPresetWebSocketHandler webSocket,
    SainServerConfigService serverConfig,
    ConfigService config
) : IOnLoad
{
    private readonly SemaphoreSlim _selectionGate = new(1, 1);

    public string? ActiveName
    {
        get { return serverConfig.Config.ForcedPresetName; }
    }

    public event Action? ActiveChanged;

    public async Task OnLoadAsync(CancellationToken cancellationToken = default)
    {
        var items = ListAll();
        if (ActiveName != null && items.Any(p => p.Name == ActiveName))
        {
            return;
        }

        var available = items.Where(p => !p.Disabled).ToList();
        var legacyPath = Path.Combine(config.ModPath, "config", "PlayerPresets.json");
        string? common = null;
        if (string.IsNullOrEmpty(ActiveName) && File.Exists(legacyPath))
        {
            common = ReadLegacySelection(await File.ReadAllTextAsync(legacyPath, cancellationToken));
        }

        var selected =
            available.FirstOrDefault(p => p.Name == common)
            ?? available.FirstOrDefault(p => !p.IsCustom && p.BaseDifficulty == "hard")
            ?? available.FirstOrDefault();
        if (selected != null)
        {
            await serverConfig.SaveAsync(selected.Name);
        }
    }

    private static string? ReadLegacySelection(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            string? selection = null;
            foreach (var player in document.RootElement.EnumerateObject())
            {
                if (
                    player.Value.ValueKind != JsonValueKind.Object
                    || !player.Value.TryGetProperty("Preset", out var preset)
                    || preset.ValueKind != JsonValueKind.String
                )
                {
                    continue;
                }

                var name = preset.GetString();
                if (string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                if (selection != null && selection != name)
                {
                    return null;
                }

                selection = name;
            }

            return selection;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public async Task ActivateAsync(string name)
    {
        await _selectionGate.WaitAsync();
        try
        {
            if (name == ActiveName)
            {
                return;
            }

            if (!ListAll().Any(p => p.Name == name && !p.Disabled))
            {
                throw new InvalidOperationException("This preset is no longer available.");
            }

            await serverConfig.SaveAsync(name);
        }
        finally
        {
            _selectionGate.Release();
        }

        ActiveChanged?.Invoke();
        await webSocket.BroadcastPresetChanged(string.Empty, EPresetSyncChange.ConfigChanged);
    }

    public IReadOnlyList<PresetListItem> ListAll()
    {
        var items = new List<PresetListItem>();

        foreach (var preset in presetGeneration.Presets.OrderBy(p => (int)p.Info.BaseSAINDifficulty))
        {
            items.Add(
                new PresetListItem(
                    preset.Info.Name,
                    preset.Info.Description,
                    IsCustom: false,
                    preset.Info.BaseSAINDifficulty.ToString(),
                    Disabled: serverConfig.Config.DisabledPresets.Contains(preset.Info.Name)
                )
            );
        }

        foreach (var name in presetService.ListCustom())
        {
            items.Add(new PresetListItem(name, Description: null, IsCustom: true, BaseDifficulty: null));
        }

        return items;
    }

    public bool CustomExists(string name)
    {
        return presetService.ListCustom().Contains(name, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Opens a preset for editing. Custom presets load as-is, defaults are cloned into an editable copy.</summary>
    public async Task<OpenedPreset?> OpenAsync(string name)
    {
        var customJson = await presetService.GetCustomAsync(name);
        if (!string.IsNullOrWhiteSpace(customJson))
        {
            var bundle = SAINJsonUtil.Deserialize<SAINPresetBundle>(customJson);
            if (bundle != null)
            {
                bundle.Info ??= new SAINPresetDefinition { Name = name };
                bundle.Info.IsCustom = true;
                bundle.Info.CanEditName = true;
                return new OpenedPreset(presetGeneration.ComposeCustom(bundle), IsNewCustom: false, OriginalName: name);
            }
        }

        var generated = presetGeneration.Presets.FirstOrDefault(p => string.Equals(p.Info.Name, name, StringComparison.OrdinalIgnoreCase));
        if (generated == null)
        {
            return null;
        }

        var deep = SAINJsonUtil.Deserialize<SAINPresetBundle>(SAINJsonUtil.Serialize(generated.ToBundle()))!;
        deep.Info ??= new SAINPresetDefinition { Name = generated.Info.Name };
        deep.Info.CanEditName = true;
        return new OpenedPreset(deep, IsNewCustom: true, OriginalName: generated.Info.Name);
    }

    public async Task SaveAsync(SAINPresetBundle bundle, string? renamedFrom = null)
    {
        bundle.Info ??= new SAINPresetDefinition();
        bundle.Info.IsCustom = true;
        bundle.Info.CanEditName = true;

        var renamed = renamedFrom != null && renamedFrom != bundle.Info.Name && CustomExists(renamedFrom);
        var sameFile = renamed && presetService.MoveIfSameFile(renamedFrom!, bundle.Info.Name);

        var json = SAINJsonUtil.Serialize(bundle);
        await presetService.SaveCustomAsync(bundle.Info.Name, json);
        await webSocket.BroadcastPresetChanged(bundle.Info.Name, EPresetSyncChange.Saved);
        if (!renamed)
        {
            return;
        }

        if (renamedFrom == ActiveName)
        {
            await ActivateAsync(bundle.Info.Name);
        }

        if (sameFile)
        {
            await webSocket.BroadcastPresetChanged(renamedFrom!, EPresetSyncChange.Deleted);
        }
        else
        {
            await DeleteAsync(renamedFrom!);
        }
    }

    public async Task<bool> DeleteAsync(string name, string? exceptSessionId = null)
    {
        await _selectionGate.WaitAsync();
        try
        {
            if (string.Equals(name, ActiveName, StringComparison.OrdinalIgnoreCase) || !presetService.DeleteCustom(name))
            {
                return false;
            }

            if (presetService.ListCustom().Count == 0 && serverConfig.ClearDisabledDefaults())
            {
                await serverConfig.SaveAsync();
            }
        }
        finally
        {
            _selectionGate.Release();
        }

        await webSocket.BroadcastPresetChanged(name, EPresetSyncChange.Deleted, exceptSessionId);
        return true;
    }

    public async Task<string?> DuplicateAsync(string sourceName, string newName)
    {
        var opened = await OpenAsync(sourceName);
        if (opened == null)
        {
            return null;
        }

        opened.Bundle.Info.Name = newName;
        opened.Bundle.Info.CanEditName = true;
        opened.Bundle.Info.IsCustom = true;
        await SaveAsync(opened.Bundle);
        return newName;
    }
}
