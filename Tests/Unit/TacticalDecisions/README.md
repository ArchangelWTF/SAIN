# Tactical decision tests

Run `dotnet run --project Tests/Unit/TacticalDecisions -c Release` from the SAIN checkout. It exercises sight continuity, ranking, personality weights, observation, stalled movement and escort identity. It also checks all nine scores in each of 64 saved COMET situations.

The expected scores and regeneration instructions are in [the reference generator](../../Reference/CombatScores/README.md). Live action selection and movement are checked by [the raid reader](../../Raid/TacticalDecisions/README.md).
