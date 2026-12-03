# Factory door and projectile observations

Run `python -B -m unittest discover -s Tests/Raid/TacticalEnvironment` from the checkout. To review a capture, run `python -B Tests/Raid/TacticalEnvironment/environment_observations.py <run-folder>`. The input is the DEV fixture's `lot35.jsonl`. Each result includes its in-game actor, episode, timestamped observations and missing cases.

The Factory door scenario covers normal and stalled interpolation (C02), the physical leaf, threshold and nearby door colliders (C03), opening direction and jam recovery (C04), and optional closing on a blocked route (C05). The projectile scenarios exercise the simulated engine's obstruction and ally checks, prepared arc, corner and doorway alternatives (G02), and the thrower's own projectile lifetime and reaction (G04). The fixture's separate native throw can establish a G04 control. G02 requires its own prepared and rechecked release followed by the corresponding spawned item.
