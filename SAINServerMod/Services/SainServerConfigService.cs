using System.Reflection;
using SAINServerMod.Models;
using SAINServerMod.Utils;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.Server;

namespace SAINServerMod.Services;

[Injectable(InjectionType.Singleton, TypePriority = OnLoadOrder.PostLoad + 5)]
public sealed class SainServerConfigService(ModHelper modHelper, JsonFileStoreUtil jsonFileStore) : IOnLoad
{
    private readonly string _path = Path.Combine(
        modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly()),
        "ServerConfig.json"
    );

    public SAINServerConfig Config { get; private set; } = new();

    private readonly SemaphoreSlim _writeGate = new(1, 1);

    public async Task OnLoadAsync(CancellationToken cancellationToken = default)
    {
        Config = await jsonFileStore.ReadAsync<SAINServerConfig>(_path) ?? new SAINServerConfig();
    }

    public async Task SaveAsync(string? activePreset = null)
    {
        await _writeGate.WaitAsync();
        var previous = Config.ForcedPresetName;
        var temporary = _path + ".tmp";
        try
        {
            if (activePreset != null)
            {
                Config.ForcedPresetName = activePreset;
            }

            await File.WriteAllTextAsync(temporary, SAINJsonUtil.Serialize(Config));
            File.Move(temporary, _path, overwrite: true);
        }
        catch
        {
            Config.ForcedPresetName = previous;
            throw;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>A session may save presets when editing is open to all, or the session is allowlisted.</summary>
    public bool IsEditingAllowed(string sessionId)
    {
        return Config.AllowClientEditing || Config.EditAllowlist.Contains(sessionId);
    }

    /// <summary>Re-enables every hidden default. Returns true if anything changed.</summary>
    public bool ClearDisabledDefaults()
    {
        if (Config.DisabledPresets.Count == 0)
        {
            return false;
        }

        Config.DisabledPresets.Clear();
        return true;
    }
}
