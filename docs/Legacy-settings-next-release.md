# Legacy SAIN settings to address after the COMET port

The SAIN 4.5.1 release (`2d1d9257`) already exposed all 40 settings below. None controlled its advertised behavior in the Release build we audited. For the next release, **fix 21 settings and hide 19 from the WebUI**. The two door toggles already hidden and the aim visualization used in Debug builds fall outside this count.

**Fix** means using the preset value where the bot makes the relevant decision. **Hide from WebUI** means removing the control from both the editor and search while keeping existing preset files readable.

## Vision, accuracy and combat

| Preset key | Decision | Rationale and expected behavior |
| --- | --- | --- |
| `Bot.Core.VisibleDistance` | Fix | Apply the base vision distance for this bot type. Difficulty multipliers should still scale that distance. |
| `Bot.Core.GainSightCoef` | Fix | Apply the spotting coefficient for this bot type. Make the label say whether increasing it speeds up or slows down detection. Test spotting time at a fixed distance. |
| `Bot.Core.AccuratySpeed` | Fix | The aiming calculation reads EFT's effective accuracy speed. Pass the configured value through and check how long this bot type takes to aim. |
| `Bot.Core.ScatteringPerMeter` | Fix | Apply the base shot dispersion per meter. Check the effective spread at a fixed range and again after reloading the preset. |
| `Bot.Core.ScatteringClosePerMeter` | Fix | EFT has a separate dispersion value for close range. Verify that changing this slider affects close-range spread independently of the standard dispersion setting. |
| `Bot.Grenade.TimeSinceSeenBeforeThrow` | Fix | A bot currently waits **3 s** after losing sight of its enemy, while the editor defaults to **4 s**. Read the setting at that check and default it to 3 s. Keep the separate rule for throwing at visible targets. |
| `Bot.Shoot.AUTOMATIC_FIRE_SCATTERING_COEF` | Hide from WebUI | EFT applies this multiplier when it switches a weapon to full auto. SAIN sets the chance of that switch to zero and selects fire modes itself. Copying this field into EFT would give players an unreliable control over SAIN burst accuracy. |

Apply the five Core fields individually. The unused Core method also writes hearing, grenade and other settings. Compare effective values before and after the fix with a standard preset and Twitch Players, then test a custom value for each bot role. [Applying settings to EFT](../SAIN/Extensions/SainSettingsExtensions.cs) · [Difficulty multipliers](../SAIN/Classes/Bot/Info/BotDifficultyClass.cs) · [Grenade decisions](../SAIN/Classes/Bot/WeaponFunction/Grenades/GrenadeThrowDecider.cs) · [Fire mode selection](../SAIN/Classes/Bot/WeaponFunction/Firemode.cs)

## Aggression and personalities

| Preset key | Decision | Rationale and expected behavior |
| --- | --- | --- |
| `Global.Mind.GlobalAggression` | Hide from WebUI | The global preset already uses `Global.Difficulty.AggressionCoef`. Keep one aggression control at this level. |
| `Bot.Mind.Aggression` | Hide from WebUI | `Bot.Difficulty.AggressionCoef` already controls aggression per bot type. The old slider also has the misleading label "Global". |
| `Personality.Behavior.General.AggressionMultiplier` | Hide from WebUI | `Personality.Difficulty.AggressionCoef` already accounts for personality. Applying both would count the same influence twice. |
| `Personality.Behavior.Cover.ShiftCoverTimeMultiplier` | Fix | Personalities already specify different factors, including 0.5 and 2. Apply the factor once to the wait before a bot considers changing cover. A factor of 1 should preserve the global timing. |
| `Personality.Behavior.Rush.CanBunnyHop` | Fix | The rush already checks `BunnyHopChance`. Require permission before allowing repeated jumps, even when the preset has a positive chance with the toggle off. The first jump in a rush has its own setting. |

[Personality defaults](../SAINServerMod/Extensions/PersonalityDefaultsExtensions.cs) · [Decision to change cover](../SAIN/Classes/Bot/Decision/EnemyDecisionClass.cs) · [Jumping during a rush](../SAIN/Layers/Combat/Solo/RushEnemyAction.cs)

## Hearing

| Preset key | Decision | Rationale and expected behavior |
| --- | --- | --- |
| `Global.Hearing.BaseHearingDelaySettings.AtPeace` | Fix | Apply this reaction delay when the bot has no active enemy. Queued sounds currently use a fixed delay of 0.2 s. |
| `Global.Hearing.BaseHearingDelaySettings.ActiveEnemy` | Fix | Apply this delay when the sound comes from the enemy the bot is already fighting. |
| `Global.Hearing.BaseHearingDelaySettings.OtherEnemy_Known` | Fix | Apply this delay when an engaged bot hears a different enemy it already knows about. |
| `Global.Hearing.BaseHearingDelaySettings.OtherEnemy_Unknown` | Fix | Apply this delay when an engaged bot hears a new enemy. Check whether the bot knew about the enemy before registering this sound. |
| `Global.Hearing.BaseHearingDelaySettings.RandomizationMin` | Fix | Use this as the lower bound for the random delay factor. Draw the factor once per sound for each listening bot. |
| `Global.Hearing.BaseHearingDelaySettings.RandomizationMax` | Fix | Use this as the upper bound for the same draw. Verify that setting both bounds to 1 gives a deterministic delay. |
| `Global.Hearing.HEARINGDELAY_SETTINGS` | Fix | Use the override for the sound type when present and fall back to the base delays otherwise. Verify that an edited override survives saving and reloading and that the reaction delay is applied once. |
| `Global.Hearing.HEAR_DISPERSION_BULLET_FELT_MOD` | Fix | When a bullet passes close by, the bot estimates the shooter's position with a fixed factor of 1. Use the setting for uncertainty when the bot did not hear the shot. Test an audible shot separately. |
| `Global.Hearing.HEAR_DISPERSION_MIN` | Fix | The lower bound for dispersion is fixed at 0 m. Make it configurable when estimating a sound's position. Preserve the existing handling for a previously known position. |
| `Global.Hearing.HEAR_DISPERSION_MIN_DISTANCE_THRESH` | Hide from WebUI | The label promises perfect localization when the listener is close to the source. The active rule uses proximity to the enemy's last known position. Connecting this slider to that rule would give it a different meaning. |
| `Global.Hearing.HEAR_MODIFIER_MAX_AFFECT_DIST` | Hide from WebUI | The label promises guaranteed detection within a radius. That would bypass hearing conditions such as obstructions and floors. |
| `Global.Hearing.BaseSoundRange_MovementTurnSkid` | Hide from WebUI | Stopping a sprint already emits a sprint sound. No distinct sound event covers both the skid and the turn described by this slider. |
| `Global.Hearing.JUMP_SOUND_RANGE` | Hide from WebUI | Duplicates "Jump Sound" (`BaseSoundRange_Jump`), which already controls how far a jump can be heard. |
| `Global.Hearing.JUMP_SOUND_INTERVAL` | Hide from WebUI | Entering the jump state triggers the sound. An extra interval could suppress the second of two actual jumps. |

For the seven delay controls, preserve sound travel time and apply the reaction delay once. Queued sounds currently use **0.2 s plus travel time**. Choose defaults that reproduce this timing, including sound-type overrides. For the two dispersion controls, the current baselines are a factor of **1** for a passing bullet and a lower bound of **0 m**. [Sound queue](../SAIN/Classes/Bot/Sense/Hearing/HearingInput.cs) · [Sound travel time](../SAIN/Classes/Player/AISoundData.cs) · [Position estimation](../SAIN/Classes/Bot/Sense/Hearing/HearingDispersion.cs) · [Bullet flybys](../SAIN/Classes/Bot/Sense/Hearing/HearingSensor.cs) · [Movement sounds](../SAIN/Classes/Player/PlayerSoundController.cs)

## Movement

| Preset key | Decision | Rationale and expected behavior |
| --- | --- | --- |
| `Global.Move.PRONE_SUPPRESS_TOGGLE` | Fix | Turning the global toggle off should prevent bots from going prone in response to suppression, even if the role allows it. With the toggle on, respect the per-bot setting. Test other reasons for going prone separately. |
| `Global.Move.BOT_NOMOVE_RECALC_TIME` | Fix | A stationary bot recalculates its path after **2 s**, while the editor shows **3 s**. Use the setting with a 2 s default and preserve immediate reactions to obstacles. |
| `Global.Move.BotSprintNotMovingCheckFreq` | Fix | The bot checks whether it is stuck every **0.5 s**. This field describes that interval and already has the same default. |
| `Global.Move.BotSprintCurrentCornerAngleMax` | Fix | A bot pauses its sprint when it is looking more than **45°** away from the next path corner. The editor shows **25°**. Use the slider with a 45° default. |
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
