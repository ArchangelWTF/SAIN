# Legacy SAIN settings in the WebUI

The audit of SAIN 4.5.1 (`2d1d9257`) found 40 settings that had no effect in Release. The client now uses **21 repaired settings**. The WebUI hides **19 obsolete controls**. The two previously hidden door controls and **Draw Aim Gizmos** are outside this count. Draw Aim Gizmos is available only in Debug builds.

Existing presets retain their saved values, including hidden fields. **Fix** indicates a working setting. **Hide from WebUI** means the setting is absent from both the editor and search.

### Existing presets

A value that used to be ignored can change how a raid feels. Check **Base spotting speed** in particular. A new role starts at 1 before preset tuning. Some Twitch Players profiles specify 0.2. At otherwise equal visibility, that means one fifth of the previous detection rate. The absolute time in a raid also depends on the environment, difficulty and the bot.

The active preset is never rewritten by this change. Saving a new value in the editor replaces the corresponding value on the next preset load.

### Release checklist for Twitch Players

- [ ] Let Harmony know that SAIN 4.5.1 ignored the three settings below. The next release reads the saved values. Recommend these changes to preserve the previous behavior for these controls.

| WebUI setting | Scope and preset key | Twitch Players | Recommended |
| --- | --- | --- | --- |
| Base spotting speed | USEC and BEAR, all four difficulties, `Core.GainSightCoef` | 0.2 | 1 |
| Max Corner Angle to Pause Sprint | All bots, `GlobalSettings.Move.BotSprintCurrentCornerAngleMax` | 25° | 45° |
| Not Moving Recalculate Time | All bots, `GlobalSettings.Move.BOT_NOMOVE_RECALC_TIME` | 3 s | 2 s |

Leave the separate `Difficulty.GainSightCoef` multipliers and hearing delays unchanged. With the original values, PMC spotting progresses at one fifth of the previous rate under equal conditions, sprint pauses on smaller turns, and a stalled bot waits an extra second before requesting a new path.

## Vision, accuracy and combat

| Preset key | Decision | Rationale and expected behavior |
| --- | --- | --- |
| `Bot.Core.VisibleDistance` | Fix | The role sets the base distance in metres. The game still applies difficulty and environmental modifiers. |
| `Bot.Core.GainSightCoef` | Fix | Higher values increase spotting speed. A value of 1 leaves the base speed unchanged. A stored value of 0.2 multiplies the speed by 0.2 before other modifiers. |
| `Bot.Core.AccuratySpeed` | Fix | Higher values increase the time to aim. The maximum aim time still applies. |
| `Bot.Core.ScatteringPerMeter` | Fix | The game uses this base spread for standard loadouts, scaled by the difficulty multipliers. |
| `Bot.Core.ScatteringClosePerMeter` | Fix | The game uses this separate base spread for loadouts it classifies as close-range. |
| `Bot.Grenade.TimeSinceSeenBeforeThrow` | Fix | Controls how long the bot waits after losing sight of a target. The default is 3 seconds. The separate permission for visible targets still applies. |
| `Bot.Shoot.AUTOMATIC_FIRE_SCATTERING_COEF` | Hide from WebUI | EFT applies this multiplier when it switches a weapon to full auto. SAIN sets the chance of that switch to zero and selects fire modes itself. Copying this field into EFT would give players an unreliable control over SAIN burst accuracy. |

The five Core fields are applied individually. Hearing, other permissions and damage keep their existing paths. Changing the preset refreshes the cached role and difficulty settings.

[Applying settings to EFT](../SAIN/Extensions/SainSettingsExtensions.cs) · [Difficulty multipliers](../SAIN/Classes/Bot/Info/BotDifficultyClass.cs) · [Grenade decisions](../SAIN/Classes/Bot/WeaponFunction/Grenades/GrenadeThrowDecider.cs) · [Fire mode selection](../SAIN/Classes/Bot/WeaponFunction/Firemode.cs)

## Aggression and personalities

| Preset key | Decision | Rationale and expected behavior |
| --- | --- | --- |
| `Global.Mind.GlobalAggression` | Hide from WebUI | The global preset already uses `Global.Difficulty.AggressionCoef`. Keep one aggression control at this level. |
| `Bot.Mind.Aggression` | Hide from WebUI | `Bot.Difficulty.AggressionCoef` already controls aggression per bot type. The old slider also has the misleading label "Global". |
| `Personality.Behavior.General.AggressionMultiplier` | Hide from WebUI | `Personality.Difficulty.AggressionCoef` already accounts for personality. Applying both would count the same influence twice. |
| `Personality.Behavior.Cover.ShiftCoverTimeMultiplier` | Fix | Scales the wait before a bot considers changing cover. The cooldown between changes and the timeout for completing a change stay independent. |
| `Personality.Behavior.Rush.CanBunnyHop` | Fix | Controls repeated jumps within one rush. An unsuccessful attempt does not consume the first jump. The initial jump has a separate permission and chance. |

[Personality defaults](../SAINServerMod/Extensions/PersonalityDefaultsExtensions.cs) · [Decision to change cover](../SAIN/Classes/Bot/Decision/EnemyDecisionClass.cs) · [Jumping during a rush](../SAIN/Layers/Combat/Solo/RushEnemyAction.cs)

## Hearing

| Preset key | Decision | Rationale and expected behavior |
| --- | --- | --- |
| `Global.Hearing.BaseHearingDelaySettings.AtPeace` | Fix | The delay when the bot has no active enemy. |
| `Global.Hearing.BaseHearingDelaySettings.ActiveEnemy` | Fix | The delay for a sound from the current enemy. |
| `Global.Hearing.BaseHearingDelaySettings.OtherEnemy_Known` | Fix | The delay when the bot hears another enemy it already knows about. |
| `Global.Hearing.BaseHearingDelaySettings.OtherEnemy_Unknown` | Fix | The delay when an engaged bot hears a new enemy. SAIN checks what the bot knew before registering that sound. |
| `Global.Hearing.BaseHearingDelaySettings.RandomizationMin` | Fix | The lower bound of the delay multiplier. Each listener samples it once per sound. |
| `Global.Hearing.BaseHearingDelaySettings.RandomizationMax` | Fix | The upper bound. Equal bounds give a constant multiplier. Reversed bounds are sorted before sampling. |
| `Global.Hearing.HEARINGDELAY_SETTINGS` | Fix | An override starts with a copy of the default delays. Editing it affects only the selected sound. Removing it restores the current defaults. |
| `Global.Hearing.HEAR_DISPERSION_BULLET_FELT_MOD` | Fix | The uncertainty multiplier for a nearby passing shot if the bot has not heard that shot. A matching audible shot keeps a factor of 1. |
| `Global.Hearing.HEAR_DISPERSION_MIN` | Fix | The minimum radius used to estimate a sound location. The existing nearby last known position still takes priority. |
| `Global.Hearing.HEAR_DISPERSION_MIN_DISTANCE_THRESH` | Hide from WebUI | The label promises perfect localization when the listener is close to the source. The active rule uses proximity to the enemy's last known position. Connecting this slider to that rule would give it a different meaning. |
| `Global.Hearing.HEAR_MODIFIER_MAX_AFFECT_DIST` | Hide from WebUI | The label promises guaranteed detection within a radius. That would bypass hearing conditions such as obstructions and floors. |
| `Global.Hearing.BaseSoundRange_MovementTurnSkid` | Hide from WebUI | Stopping a sprint already emits a sprint sound. No distinct sound event covers both the skid and the turn described by this slider. |
| `Global.Hearing.JUMP_SOUND_RANGE` | Hide from WebUI | Duplicates "Jump Sound" (`BaseSoundRange_Jump`), which already controls how far a jump can be heard. |
| `Global.Hearing.JUMP_SOUND_INTERVAL` | Hide from WebUI | Entering the jump state triggers the sound. An extra interval could suppress the second of two actual jumps. |

New presets use **0.2 seconds plus sound travel time** for queued sounds, with a fixed multiplier of 1 and no sound overrides. The delay is captured when the sound is received. Impact callbacks already occur at the listener, so they use the reaction delay without adding travel time. A pending impact is discarded if its source is no longer active or the listener has entered combat. The initial uncertainty multiplier is 1 and the minimum radius is 0 metres.

[Sound queue](../SAIN/Classes/Bot/Sense/Hearing/HearingInput.cs) · [Sound travel time](../SAIN/Classes/Player/AISoundData.cs) · [Position estimation](../SAIN/Classes/Bot/Sense/Hearing/HearingDispersion.cs) · [Bullet flybys](../SAIN/Classes/Bot/Sense/Hearing/HearingSensor.cs) · [Movement sounds](../SAIN/Classes/Player/PlayerSoundController.cs)

## Movement

| Preset key | Decision | Rationale and expected behavior |
| --- | --- | --- |
| `Global.Move.PRONE_SUPPRESS_TOGGLE` | Fix | Going prone in response to suppression requires both global and role permission. Other reasons for going prone keep their own checks. |
| `Global.Move.BOT_NOMOVE_RECALC_TIME` | Fix | The delay before recalculating a path after movement stalls. Defaults to 2 seconds. Obstacles can still trigger an immediate recalculation. |
| `Global.Move.BotSprintNotMovingCheckFreq` | Fix | The interval between checks for progress towards a corner. Defaults to 0.5 seconds. |
| `Global.Move.BotSprintCurrentCornerAngleMax` | Fix | The largest angle between the current view and the next path corner before the bot pauses its sprint. Defaults to 45 degrees. |
| `Global.Move.BotSprintNotMovingThreshold` | Hide from WebUI | The slider describes distance traveled since the previous check. The detector measures progress toward the next corner. A bot running in circles illustrates why those measurements differ. |
| `Global.Move.EditSprintSpeed` | Hide from WebUI | The toggle promises a choice between two sprint speed models. The movement code has no such switch. Introducing one would add a new mechanic. |

[Stuck detection and sprint turns](../SAIN/Classes/Bot/Mover/BotPathData.cs) · [Going prone under suppression](../SAIN/Classes/Bot/SAINCoverClass.cs)

## Diagnostics and flashlight

| Preset key | Decision | Rationale and expected behavior |
| --- | --- | --- |
| `Global.General.Debug.Gizmos.DebugDrawBlindCorner` | Hide from WebUI | The checkbox has no effect on the display of blind-corner raycasts. |
| `Global.General.Debug.Gizmos.DebugDrawRecoilGizmos` | Hide from WebUI | No recoil visualization reads this setting. |
| `Global.General.Debug.Gizmos.DebugSearchGizmos` | Hide from WebUI | The checkbox does not control markers for the start and end of a search peek. |
| `Global.General.Debug.Gizmos.DrawDoorLinks` | Hide from WebUI | The door-link visualization has no reader for this setting. |
| `Global.General.Debug.Gizmos.DrawLightGizmos` | Hide from WebUI | The light-volume visualization has no reader for this setting. |
| `Global.General.Debug.Gizmos.DrawNavMeshSamplingGizmos` | Hide from WebUI | This control does not display navigation mesh samples. |
| `Global.General.Debug.Logs.DebugHearing` | Hide from WebUI | This checkbox emits no hearing calculation logs. Keep the logging controls that work. |
| `Global.General.Flashlight.SillyMode` | Hide from WebUI | The field has no identifiable behavior or description of an effect a player could configure. |

## Verification

- [WebUI checks](../Tests/Unit/TacticalEditorView/LegacySettings.cs) cover visibility, search, reset, overrides and preset round trips. Run the project in Release and Debug to check the aim overlay.
- [Behavior checks](../Tests/Harnesses/LegacyBehavior/Verify.ps1) exercise the production methods against controlled input and a simulated clock.
- [Preset integration](../Tests/Integration/LegacyPreset/Verify.ps1) loads the compiled client and game assemblies. It compares all five native values for each role and difficulty in a generated Hard preset and a saved preset. It also checks a custom edit and reloading the original values. Pass `-SptRoot` and `-Preset` to select an installation and preset.
- These checks run outside a raid. Native distance and speed values precede map, weather and encounter conditions.
