# Factory door evidence

Run `python -B Tests/Raid/FactoryDoor/factory_evidence.py <trial-directory>` on one capture containing `accepted.json`, `setup.json` and `result.json`. Python's standard library is sufficient. The private DEV raid driver imports the same evaluator. Run the synthetic checks with `python -B -m unittest discover -s Tests/Raid/FactoryDoor`.

A passing C01 case requires the filmed PMC to act on a shut door, open it and cross the measured opening in one continuous sequence. The reader also requires the same PMC's native C01 slowing or recovery event on that exact door during the passage. It checks the scenario, profile, opponent, loaded mod set, session, timestamps and restored slowing radius. A successful passage driven by ordinary SAIN door handling alone is reported as inconclusive.

`controlledApproach` confirms that the PMC started aligned with the measured opening, that its proposed route crossed both the navigation link and the closed door's collider, and that the opposing bot remained held when the subject was released. `activeRouteSamples` counts observations of the subject's own moving SAIN path aimed through both planes while its voxel contained the matching link. At least one such observation must be within one second of the native action during the physical passage. Earlier captures without this evidence remain inconclusive when replayed.

Exit codes are 0 for a witnessed pass, 1 for an inconclusive trial, and 2 for invalid or unreadable evidence. Keep private captures outside the repository or under the ignored `Tests/Artifacts/` directory.

`interactionCap` is a separate observation. It measures the speed limit received by the actor's movement command during its own door interaction, with the leaf blocking the intended route inside the slowing radius and the requested speed above the cap. A qualified command at the configured cap is reported as observed. A qualifying command with a different limit or a sprint request is reported as a mismatch. A normal crossing can pass without exercising this condition.
