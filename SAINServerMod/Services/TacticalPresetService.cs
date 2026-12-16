using SAIN.Preset.Shared.Tactics;
using SPTarkov.DI.Annotations;

namespace SAINServerMod.Services;

[Injectable(InjectionType.Singleton)]
public sealed class TacticalPresetService(ConfigService config)
{
    private readonly TacticalPresetStore _store = new(Path.Combine(config.ModPath, "config", "TacticalPresets.json"));

    public TacticalLibrary Read()
    {
        return _store.Read();
    }

    public TacticalProfile Active()
    {
        return _store.Active();
    }

    public TacticalProfile Active(out bool humanOpponentsOnly)
    {
        return _store.Active(out humanOpponentsOnly);
    }

    public void SetHumanOpponentsOnly(bool enabled, long revision)
    {
        _store.SetHumanOpponentsOnly(enabled, revision);
    }

    public void Save(TacticalProfile draft, long revision, string? originalName = null)
    {
        _store.Save(draft, revision, originalName);
    }

    public void Delete(string name, long revision)
    {
        _store.Delete(name, revision);
    }

    public void Activate(string name, long revision)
    {
        _store.Activate(name, revision);
    }
}
