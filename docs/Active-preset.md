# Reading the active SAIN preset

Server mods can inject `SAINServerMod.Services.ActivePresetService`. Reference
`SAINServerMod.dll` and `SAIN.Preset.Shared.dll` from the server mod, and let SPT
load SAIN's own copies at runtime. Make sure SPT discovers the SAIN assemblies
before scanning your server mod. For example, the `TwitchPlayers` folder sorts
after `Solarint-SAIN-ServerMod`.

```csharp
using SAIN.Preset.Shared.Preset;
using SAINServerMod.Services;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;

[Injectable(TypePriority = OnLoadOrder.PostLoad + 7)]
public sealed class ReadPreset(ActivePresetService presets) : IOnLoad
{
    public async Task OnLoadAsync(CancellationToken cancellationToken)
    {
        SAINPresetBundle? preset = await presets.GetActivePresetAsync();
        if (preset == null)
            return;

        // Read preset.Info, GlobalSettings, BotSettings, Personalities and GearStealthValues.
    }
}
```

SAIN resolves the server selection at `OnLoadOrder.PostLoad + 6`. If your mod also
has early startup work, keep it in a separate handler. The API returns null when
the selection is unavailable. Invalid JSON raises a `JsonException`.

Each call returns a fresh, independent copy of the selected built-in or custom
preset. It includes registered bot types and applies Combat Tactics to
`GlobalSettings`, including the Off mode. To also read the tactical profile's
name and player-only filter, inject `TacticalPresetService` and call
`Active(out bool humanOpponentsOnly)`.

Changes to the copy stay local. Read again after a WebUI change. A full snapshot
can involve a disk read and a deep copy, so avoid polling it on every bot update.
