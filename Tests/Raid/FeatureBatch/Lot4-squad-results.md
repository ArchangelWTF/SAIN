# Squad actions on Customs

The DEV scenes use two PMCs in the same EFT group. The fixture supplies the opponent, sighting and level geometry. SAIN owns route selection, roles and item use. HORIZON records from a participant's perspective. The private dashboard indexes clips by raid, participant and time.

| Action | Observed in the game | Reproduction or regression check |
| --- | --- | --- |
| Crossfire (S01) | An ally could see the contact. Its partner moved to another angle and acquired sight of the same opponent. | The reader checks the actor, movement and opponent identity across the change. |
| Secondary entrance (S02) | At 142.34 seconds of Customs raid `05e2279b`, the same PMC went from approaching to watching the second gas station entrance. The two EFT doors were `door_custom_AZS_00005` and `door_custom_AZS_00003`. | The scene supplies an opponent and requests a decision from the native planner. The reader checks the two distinct exits, movement of the same actor and continuity of the target. |
| Supported flank (S03) | At 210.40 seconds of the same raid, the flanker covered 0.9 m while its partner ran the support action against the same opponent. | The scene requests a native maneuver. The reader checks overlapping samples from two distinct members of the group and measures the flanker's displacement. |
| Yield to the firing lane (S07) | The mover stepped aside as a teammate fired during raid `e4b58048`. | The reader pairs the native command with before and after positions of the PMC. |
| Coordinated grenade (S10) | At 226.92 and 253.94 seconds of raid `f298c27d`, the engine acknowledged two different items released against the DEV avatar. The other PMC held the angle during each release. | The actor, item, target, partner and time must agree. A lost partner or a lone throw has a separate outcome. |
| Watch building exits (S11) | At 312.65 seconds of raid `f298c27d`, two PMCs ran `SiegeWatchAction` at distinct exits of the Customs warehouse container. A second pair watched those exits at 297.67 seconds of raid `05e2279b`. Both runs recorded interruptions. | The original fixture refreshed the sighting every second. The second run supplied one sighting per member. The lifecycle harness checks that an interrupted watch requires a new observation to restart. |

Use the plan in [lot4-squad-rehearsal.json](lot4-squad-rehearsal.json) with the DEV runner for the secondary entrance, flanking pair and building watch. It reserves 18 minutes including setup. Current feature verdicts and the full event records are in the migration dashboard.
