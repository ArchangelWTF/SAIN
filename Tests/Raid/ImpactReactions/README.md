# Replaying A15 and P07 raid evidence

Run these commands from the SAIN checkout with Python 3.9 or later. The reader uses the standard library and runs outside the game.

```text
python -B Tests/Raid/ImpactReactions/impact_evidence.py path/to/one-trial
python -B Tests/Raid/ImpactReactions/impact_evidence.py Tests/Raid/ImpactReactions/fixtures/sain-a15
python -B -m unittest discover -s Tests/Raid/ImpactReactions
```

Copy `accepted.json`, `setup.json` and `result.json` from the same trial directory. P07 also needs `p07.json`. Both tracked examples in `fixtures/` are synthetic. Store real private captures in the ignored `Tests/Artifacts/` directory or elsewhere outside the repository.

- **A15** matches the subject, shooter, stimulus, UTC window and Unity timestamps. It reports whether SAIN selected and accepted the cover decision and whether the PMC was already seeking cover when hit. A decision and measured displacement alone cannot establish that the impact caused the bot to reach a physical cover point.
- **P07** checks the ordinary-role control and two hits after a temporary brain registration. It checks the personal injury contact, the under-fire position, counter deltas, the near-hit exclusion from A15 and restoration of the registration. It does not establish compatibility with a specific third-party bot mod.

The output is a JSON observation. Exit code 0 means the scenario's observation was confirmed. Code 1 means the behavior failed, did not occur, or could not be established. Code 2 means the input could not be read or its identity was inconsistent. The reader compares the SAIN and COMET identifiers supplied by the recording. The migration driver separately checks the installed binary hash, the camera, frame completeness, roster and replay. Reading this folder alone does not verify those independent checks.

The A15 comparison follows COMET's incoming-fire cover response. The P07 reference is R_F's SAIN zzap injury response as adapted in COMET. The shared motion analysis and trial observations originate from the COMET-to-SAIN migration tests.
