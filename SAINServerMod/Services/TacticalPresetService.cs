
using SAIN.Preset.Shared.Tactics;
using SPTarkov.DI.Annotations;

namespace SAINServerMod.Services;

[Injectable(InjectionType.Singleton)]
public sealed class TacticalPresetService(ConfigService config)
{
    private readonly TacticalPresetStore store = new(Path.Combine(config.ModPath, "config", "TacticalPresets.json"));
    public TacticalLibrary Read() => store.Read();
    public TacticalProfile Active() => store.Active();
    public void Save(TacticalProfile draft,long revision) => store.Save(draft,revision);
    public void Activate(string name,long revision) => store.Activate(name,revision);
}

