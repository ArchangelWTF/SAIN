# Tactical decisions and search in a DEV raid

From the SAIN checkout run `python -B -m unittest discover -s Tests/Raid/TacticalDecisions` to test the reader. To inspect a captured raid, run `python Tests/Raid/TacticalDecisions/decision_observations.py <run-directory>`. The output gives each condition's episode, actor, target and timestamps. Verify the DEV identity, candidate SHA-256 and module MVID before accepting the result.

| DEV scenario | Required observation |
| --- | --- |
| Brief and sustained contact loss | A03 holds during the brief physical occlusion, reacquires on return and expires during the sustained one. |
| Hidden refusal and visible choices | A01 moves to the next admissible choice after a refusal. A02 starts its selected native action and makes different choices at near and distant cover. |
| Plan progress and handoff | A12 reports real movement, a pause and arrival for one actor and contact. A13 distinguishes returning control from the next native action and preserves the owner of an in-progress animation. |
| Sound, approach and release | P02 restores normal gait after the quiet approach. P08 walks towards the same heard mark, then observes the opponent again. P09 releases both an empty visited mark and a search that never started moving. |
| Environment and ORBIT | P10 requires an indoor ceiling, an outdoor overhang and open sky. I02 follows the same bot from SAIN through ORBIT sleep and wake, then back to SAIN. |

P08 can also be witnessed in an ordinary encounter. The reader matches the native
silent search with an unseen, personally heard contact at least 15 seconds old,
follows consecutive body samples to the same sound mark, and checks that the
bot visits it and switches action when the target comes into view.

Use `--p10-reference <run-directory>` to include map evidence from a second completed raid using the same candidate. Each reference needs an independent session identity.

The DEV runner can end a scheduled card early with `decision_completion.resolved(card, variant, rows, subject, hostile)`. Supply the journal through the current tick, including the current `pair` record. The result lists the contract clauses witnessed on that pair and episode. An empty list means the card should keep running. The search-silence card requires the quiet approach, normal gait recovery, visit to the sound mark, contact release and reacquisition. The separate search-stall card waits for the 45-second native release.
