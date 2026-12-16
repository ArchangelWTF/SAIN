# Tactical logging

Open **Presets > Global Settings > General > Diagnostics** for the selected SAIN preset. Enable **Write tactical observations to a per-raid journal** to save JSONL under `BepInEx/SAIN/TacticalJournal`. Each raid gets its own file.

| Quiet mode | Log level | Data in the local journal |
| --- | --- | --- |
| On | Any | Raid boundaries, map, effective configuration, captured module faults and a closing summary |
| Off | Warnings | The same lightweight journal |
| Off | Info | Adds action requests and their outcomes, shots, hits, deaths, weapon changes and control handoffs |
| Off | Debug | Adds the options a bot considered, their scores and the reason an option was refused |

A fresh preset defaults to Quiet on, Warnings selected and the local journal off. Quiet takes priority over the level. With Quiet off, SAIN also forwards its messages at the chosen level to BepInEx. Warnings and errors always pass SAIN's filter. BepInEx controls which of these messages reach its console and disk log. The separate preset-selection log still reports startup information.

**Record essential tactical events** and **Record extended tactical events** control what SAIN offers Satellite. Either setting can be used with any local verbosity. **Record a session for external CPU sampling** is independent.

An entry names the bot by its profile ID in `Actor` and its enemy in `Target`. A `combat / shot` entry records a shot that happened.

SAIN uses its own JSONL schema. The closing summary reports how many entries were written and skipped.
