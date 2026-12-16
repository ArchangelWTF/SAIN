# Tactical role gate

Run `python -B -m unittest discover -s Tests/Raid/TacticalAudience`. Feed a single raid's verified observations to `audience_observations.audit(rows)`.

The Factory DEV fixture selects two original SPT `assault` profiles. One has the ordinary scav identity and one has a server-generated `MainProfileNickname`. The test checks the server marker before body creation and after native activation. Each actor must produce the expected result for all four combinations of PMC and AI player-scav settings. The USEC and BEAR controls exercise the PMC setting independently.
