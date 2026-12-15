# DEV raid evidence

Run `python -B -m unittest discover -s Tests/Raid/FeatureBatch` from the SAIN checkout.

An explicit card that encounters a scenario error records `card-error` with its session, Unity world, pair, card, variant, failing step and exception. The reader retains native observations recorded before that event. A subsequent card can provide evidence after two independent cleanup records.

1. `actors-retired` identifies the same pair and reports zero actors remaining in the game registries, spawner, SAIN and HORIZON.
2. `card-reset` confirms all scene inputs were released in that world and refers to the same registry result.

An interrupted run's final card can have a pending cleanup. A completed run or a later card requires the full cleanup. Journals recorded before per-card recovery continue to use the original run and module identity checks.

If EFT ends a scheduled DEV raid with `raid changed`, the review can salvage completed cards. The request, environment, initial world and result must agree on profile, candidate and session. Each retained episode must have a matching `pair` and `actors-retired` with six empty registries. The report lists omitted episodes in `excludedEpisodes`. Its run stays incomplete and cannot establish the two-world cleanup contract.

## First aid and close contact on Factory

Link `DevFirstAidContactTrial.cs` into the local DEV fixture. Use a fresh USEC/BEAR pair per card, with `EquipBleedKit` set for the USEC. Run card 4 with the variants `aid-threat`, `aid-safe`, then `aid-threat` again, allowing 25 seconds per pair after setup. For consistent sight lines, request the Factory site at `door_Factory_Rework_Admin_Office_00001` for all three pairs. Call the same trial instance with `Tick(episode, variant == "aid-threat", world, actors.Usec, actors.Bear, Record)` from the feature batch update at least 30 times per second.

The trial waits for spawn actions to settle, injures the left arm, requests first aid through SAIN and keeps the opponent out of sight until the kit is in hand. It blocks damage from either participant to isolate interruption from the game's hit response. Observe the actual contact flags and the hands controller.

- Require a successful `aid-request` and an `aid-sample` with the kit in hand and a pending SAIN receipt. Discard a native or third-party start.
- In the two contact cases, time from the first visible and shootable sample within 10 metres. Require an interrupted receipt followed by `aid-restored`, with neither a pending receipt nor an active medical state. Check for repeated starts while exposed.
- In the protected case, require a health increase and no interruption. In every case, verify actor cleanup before accepting the next pair.
