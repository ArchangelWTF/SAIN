using SAIN.Preset.Shared.Tactics;
using SPTarkov.DI.Annotations;

namespace SAINServerMod.Services;

[Injectable(InjectionType.Singleton)]
public sealed class TacticalPresetService(ConfigService config)
{
    private readonly TacticalPresetStore store = new(Path.Combine(config.ModPath, "config", "TacticalPresets.json"));

    public TacticalLibrary Read()
    {
        return store.Read();
    }

    public TacticalProfile Active()
    {
        return store.Active();
    }

    public TacticalProfile Active(out bool humanOpponentsOnly)
    {
        return store.Active(out humanOpponentsOnly);
    }

    public void SetHumanOpponentsOnly(bool enabled, long revision)
    {
        store.SetHumanOpponentsOnly(enabled, revision);
    }

    public void Save(TacticalProfile draft, long revision, string? originalName = null)
    {
        store.Save(draft, revision, originalName);
    }

    public void Delete(string name, long revision)
    {
        store.Delete(name, revision);
    }

    public void Activate(string name, long revision)
    {
        store.Activate(name, revision);
    }
}
