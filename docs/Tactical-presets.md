# Tactical presets in the SAIN WebUI

The COMET port will add a **Combat Tactics** tab next to **Bot Settings**. The tab will host the tactical preset selector and the behavior settings for the selected tactical preset.

| Selection | Owns | Initial selection |
| --- | --- | --- |
| SAIN preset | Existing SAIN global, bot, personality and gear settings | Keep the existing SAIN selection, including third-party presets. |
| Tactics preset | The behavior settings migrated from COMET | Use **Hard** on a fresh setup. A saved or migrated selection takes precedence. |

For example, someone using the third-party Twitch Player preset can switch from Normal to Hard tactics during configuration, then switch to a different SAIN preset and keep Hard tactics. Saving tactics must preserve the third-party preset file byte for byte. Comparing against Twitch Player with standalone COMET is useful for port validation. All supported SAIN presets can use the same tactical library.

Easy, Normal and Hard are protected tactical templates. Personal tactical presets can be edited and exchanged independently. Importing an old COMET preset should preview the changes, identify fields awaiting migration and preserve the original file. Saving a draft and activating a preset are separate operations. The UI should show when changes apply on the next raid.

During migration the injury settings are temporarily stored in the native Cover and Mind sections. Move their saved values to the tactical model when introducing independent selection. Each setting should have one runtime owner and one editable control.

The Factory port also uses temporary fields under `GlobalSettings.General`. Preserve the two role switches (`TacticsForPmcs` and `TacticsForAiPlayerScavs`) and the `Doors.DoorTransit*` fields for enablement, anticipation distance, slowing distance, speed cap and blocked time. `Doors.NativeDoorEntry` currently governs the wait for an existing breach animation. The full D15 selector still needs integration. `Tests/Unit/TacticalSettings` covers older presets, custom values and the separate role scopes.

The WebUI will become the sole configuration interface. Before retiring F6, verify that players can activate a preset from the web, keep existing selections through a restart, respect host settings in coop, and switch either selector without changing the other. Exercise first launch with Hard and upgrades from each saved tactical selection.

Expose tactics without requiring a SAIN preset bundle to be open. The tactics editor needs its own draft and save, cancel and activation commands. A tactical edit with Twitch Player open must preserve the SAIN preset selection and must not create a modified copy of that preset.
