# Choosing presets in the SAIN WebUI

Press **F6** in game or open **SAIN → Presets** in the SPT server web interface, then click a preset name. You can rebind the shortcut in **F12 → SAIN → SAIN Editor → Open Editor Shortcut**. **Active preset** shows the selection shared by every SPT profile. Clients at the game menu apply the change immediately. Clients in a raid apply it when they return to the menu.

| Selection | Applies to | Where to change it |
| --- | --- | --- |
| SAIN preset, including third-party presets | Bot settings, personalities and equipment settings for all players | **Presets** |
| Tactical preset | The server's combat tactics across SAIN presets | Select a difficulty or custom profile in **Combat tactics** |

The server saves the selection in `ServerConfig.json`. On upgrade it keeps an existing server choice or imports a common choice from the previous per-player file. If the players chose different presets, it selects the available standard **Default** preset, falling back to the first available preset. Tactical profiles are stored in `config/TacticalPresets.json`. A new tactical library starts on **Hard**.

**Easy**, **Normal** and **Hard** are protected templates. Click a difficulty card to apply that profile. The header shows both active presets.

The editor opens in **Bot roles** with the options folded. A chevron beside a tactic's name means it has more settings. Click the name to open or close them. The On/Off switch works independently. Searching or filtering reveals matching options, and clearing the filter restores the sections you opened. Each setting explains what it changes during a raid. Switching a tactic off dims its parameters. You can still prepare values for the next time you enable it. Tables put each personality in a separate column so you can compare or edit the same setting across bots. A shared column edits a value used by both named personalities.

Editing a built-in profile starts a personal copy. Save it, then select its name under **Custom profiles** to use it. Saving edits to an already active custom profile updates it at the menu.

**Profile tools** lets you change the base for inherited values, compare individual settings with another difficulty, export JSON or import an existing COMET profile as a draft. You can discard a draft at any time. Switching tactics preserves the active SAIN preset and its file.

## Suppressive fire into bushes

Open **Combat tactics → Combat decisions → Suppressive fire into bushes**. You can turn it off or adjust how often bots react to rustling (40%) and gunfire (65%) within 35 m. The 4 s cooldown starts when the bot decides whether to fire, even if it decides against it.

Lower **Aim radius** from 1.1 m to group shots closer to where the bot heard the sound. The bot can still misjudge the location. Even at 100% chance, it needs a clear shot and will hold fire if a teammate is in the way.

## DEV regression check

The [browser test](../Tests/Raid/ServerPresets/check_web.py) clicks a standard preset, selects Twitch Players, reloads the page and switches tactics to Normal. Run its `normal` stage on DEV, restart the server, then run `hard`. Pass the same `--url` each time. Use `--self-signed` for the local test certificate and `--preset-file` to compare the original preset's SHA-256 across stages. The client's **SAIN Presets** log records the effective preset, tactical profile and corner prefire chance.
