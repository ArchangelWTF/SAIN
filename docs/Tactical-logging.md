# Tactical logging

Open **Presets > Global Settings > General > Diagnostics** for the selected SAIN preset. Enable **Write tactical observations to a per-raid journal** to save JSONL under `BepInEx/SAIN/TacticalJournal`. Each raid gets its own file.

| Quiet mode | Log level | Data in the local journal |
| --- | --- | --- |
| On | Any | Raid boundaries, map, effective configuration, captured module faults and a closing summary |
| Off | Warnings | The same lightweight journal |
| Off | Info | Adds action requests and their outcomes, shots, hits, deaths, weapon changes and control handoffs |
| Off | Debug | Adds candidate scores, reasons for refusals, rolls, execution details and sampled measurements |

A fresh preset defaults to Quiet on, Warnings selected and the local journal off. Quiet takes priority over the level. With Quiet off, SAIN also forwards its messages at the chosen level to BepInEx. Warnings and errors always pass SAIN's filter. BepInEx controls which of these messages reach its console and disk log. The separate preset-selection log still reports startup information.

**Record essential tactical events** and **Record extended tactical events** control what SAIN offers Satellite. Either setting can be used with any local verbosity. **Record a session for external CPU sampling** is independent.

## Comparison with detailed COMET raids

The comparison used 20 retained COMET files marked `diagnosticMode=detailed` and five native SAIN raid journals captured before this change. They came from different raids. COMET contained 19,453 evaluation records. Native SAIN already recorded 2,749 shots, 1,164 hits, 96 deaths and 58,617 rejected decision candidates in this sample.

| Subject | What Debug records in SAIN |
| --- | --- |
| Choosing an action | Ranked alternatives, scores, contact and health context, the reason an option could not run, and the execution progress of the selected action |
| Opening shot and disengagement | Aim choice, target settle time and range for a confirmed opening shot. An avoidance or withdrawal decision records the roll that the bot actually used |
| Movement and doors | Snapshots of the current contact maneuvers, cover scans and escape probes, door plan and step, reservation owner and deadline when available, and maintenance or transit reasons |
| Equipment and treatment | Rifle and pistol selection, source and destination for changes, ammo and readiness, reload recovery, magazine pickup stages and position, treatment choice and posture |
| Perception and squads | Hearing range, grenade and impact estimates, lighting before and after the local adjustment, squad selection reasons and witnessed losses |
| Raid lifecycle | Build identifier, active SAIN and tactical presets, bot identity, ownership transitions, cleanup duration and a count of written entries by feature or kind |

To investigate a bot, find its nickname in an `actor / identity` entry, then follow its profile ID across `Actor` and `Target`. An accepted fire check records a target that SAIN could engage. A `combat / shot` entry records a shot that happened. Repeated sensor and movement measurements have sampling intervals. A `snapshot` may describe the same ongoing maneuver in successive samples.

SAIN uses its own JSONL schema. COMET's report-delivery queue statistics and counts of individual Harmony corrections (`C11`) measured work in the old standalone plugin. The native port has no equivalent invocation for those counts. The SAIN closing summary reports writing and observer outcomes, including skipped invalid payloads.
