# DEV raid evidence

Run `python -B -m unittest discover -s Tests/Raid/FeatureBatch` from the SAIN checkout.

An explicit card that encounters a scenario error records `card-error` with its session, Unity world, pair, card, variant, failing step and exception. The reader retains native observations recorded before that event. A subsequent card can provide evidence after two independent cleanup records.

1. `actors-retired` identifies the same pair and reports zero actors remaining in the game registries, spawner, SAIN and HORIZON.
2. `card-reset` confirms all scene inputs were released in that world and refers to the same registry result.

An interrupted run's final card can have a pending cleanup. A completed run or a later card requires the full cleanup. Journals recorded before per-card recovery continue to use the original run and module identity checks.

If EFT ends a scheduled DEV raid with `raid changed`, the review can salvage completed cards. The request, environment, initial world and result must agree on profile, candidate and session. Each retained episode must have a matching `pair` and `actors-retired` with six empty registries. The report lists omitted episodes in `excludedEpisodes`. Its run stays incomplete and cannot establish the two-world cleanup contract.
