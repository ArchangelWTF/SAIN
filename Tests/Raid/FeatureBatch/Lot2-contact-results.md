# Contact tactics on Factory and Woods

DEV solo, 2026-12-04. The campaign exercised the 15 remaining ports in batch 2 alongside four previously partial features. Each scene used a pair of disposable PMCs. The harness controlled circumstances such as visibility and initial placement, then recorded what the SAIN client actually did.

| Map | Run | Client commit | Completed scenes | Recordings |
| --- | --- | --- | ---: | ---: |
| Factory | `98bec0a5` | `51093f6f` | 5/9 | 5 |
| Factory | `b27c8c61` | `7ce32108` | 4/4 | 4 |
| Woods | `5cc7cb31` | `7ce32108` | 2/2 | 2 |
| Woods | `ac908d90` | `687d9756` | 1/2 | 1 |

The first Factory run could not acquire another active PMC pair. The remaining Factory cases ran together in the next session. On the final Woods run both EFT owners spawned for the second scene, but the pair did not meet all readiness checks before its budget expired. That scene contributed no positive or negative gameplay evidence. The runner returned to the menu, closed its processes and restored the DEV installation.

## Evidence from the initial four raids

- **Validated** L05, M01, M04, M07.
- **Ported, no positive raid observation** M02, M03, M05, M06, M08, M12, E04.
- **Partial** M11, M13, M14, A14-CLIENT, A05, A14, E03, M10.

L05 recorded 668 native samples on AI targets, including modified and neutral values. Human-target handling was checked offline. M01 recorded 4 displacements while SAIN owned the route. Initial placements by the fixture are excluded. M04 recorded 29 physical lean confirmations. M07 recorded 27 native look commands. The Freeze action tests also check that a shot takes priority over an angle watch.

### Outdoor scenes

- `5cc7cb31` recorded 139 observations, 0 while the subject occupied a native cover point. The fixture recorded 0 initial-cover acquisitions.
- `ac908d90` recorded 119 observations, 24 while the subject occupied a native cover point. The fixture recorded 1 initial-cover acquisitions.

In the second Woods run, the bot occupied its initial cover and the native relocation decision rolled to stay. The native feint action started and the firearm controller accepted a magazine check. No full sprint peek and return were recorded. The other PMC adjusted its retreat heading and moved, with one recorded weave. The final destination was not established.

The magazine check occurred about three seconds after the recording ended. It is supported by telemetry. For subsequent outdoor scenes the recorder waits for the target to disappear behind the obstacle (up to 18 seconds) and then records 20 seconds.

A05 still needs the medical and reload decisions. A14 needs a coordinated assault with an escort. For E03, count a scored repeat opening. For M10, check that the travel action lowers the sights and that the bot can aim again.

## Follow-up campaign

| Map | Run | Client commit | Scenarios scheduled | Clips |
| --- | --- | --- | ---: | ---: |
| Woods | `e678d5bd` | `d70cabd6` | 2 | 2 |
| Factory | `e43b2623` | `d70cabd6` | 4 | 3 |
| Woods | `b08cef48` | `c487bd45` | 2 | 2 |
| Factory | `40ae8c50` | `9b7d88ca` | 5 | 5 |
| Factory | `2189037c` | `9b2958fe` | 3 | 3 |

**M10, travel sights.** In Factory run `e43b2623` the same PMC lowered its sights and resumed aiming at the same target in cover. The last lowered sample was at 76.85 seconds and the recovery was at about 94.7 seconds. Seventy continuous samples cover the gap. The fixture last touched ADS before the final lowered sample. The recovery occurs outside the clip.

**E04, tactical outcome history.** On Woods, MatthewDeorum and Toni515_ each had a real contact. The fixture supplied comparable histories of zero, one and two unfavorable outcomes. Their push score was 50, 50 and 40 respectively. Hold scored 45 and took priority only after the second unfavorable outcome. Urgency preserved the original choice with a score of 50. This trial measures scoring with a controlled history. Separate checks cover attributing injuries and expiring old observations.

**M13, relocation.** Toni515_ reached and held the selected cover 11.56 m from the start in `b08cef48`. Movement occurred on the route owned by the action. The case includes a HORIZON clip.

**Partial observations.** M14 reached the exposed stage on Woods before the native return route was refused. The corrected candidate passed the route checks offline. No full return was observed in the next Woods raid. M12 had accepted jumps on Woods and Factory, with no attributed airborne shot. M11 changed heading while retreating. Two opposite changes on the same route remain to be captured. In `40ae8c50`, M02 stopped twice without a recorded shot inside either pause. M08 requested a step 14 times while holding an angle. The body stayed at the same coordinates throughout those samples. E03 registered at most one appearance in that raid.

**Corner action candidate.** Commit `9b2958fe` fills the native eligibility fields for M06, which had always retained their initial false values. M05 now requests and releases a specific bounded native path. A DEV-only control in `25682bcc` selects the parent action for one known pair. Real sight, path acceptance, style choice, movement and shots are measured separately. The client passed 832 contact checks and 73 compiled binding checks. The FeatureBatch suite passed 53 checks.

**M05 and M08, Factory.** In `2189037c`, the first subject lost sight of the target, selected the lean-in variant and advanced 0.61 m toward its native pursuit destination between two samples. The event occurs 4.1 seconds into the first clip. In the next scene a different subject advanced 0.51 m toward the requested angle while Freeze retained the same destination. The M08 movement took place after the clip ended. The reader excludes changes of actor, target, destination and fixture placement. No attributed M06 shot was recorded in the three scenes. E03 reached two registered appearances without a positive hold bonus.

**Historical COMET comparison.** The existing Factory reference `7bebc85f` contains 20 M03 route requests in the base journal segment. The eight-map reference index has no M06 events. These counts describe the selected recordings and do not estimate how often the tactics occur. No additional COMET reference raid was run.

The subsequent `d254c481` guard yields a corner route immediately when SAIN reports incoming fire or a new target. Its client passes 74 binding checks. The Factory capture above used `9b2958fe`.

## Reproducing the checks

Run `Tests/Verify.ps1` from the fork. The contact binding harness also accepts a candidate client DLL through `Tests/Harnesses/ContactBindings/Verify.ps1 -Assembly <path>`. The corrected client passes 32 compiled call checks. The earlier client fails the checks for the sprint legs, stance handling and steering priority.

Use `factory-contact-maneuvers.json` and `woods-contact-maneuvers.json` with the DEV raid runner for the initial scenes. The follow-up plans are `lot2-directed-contacts.json`, `lot2-directed-factory-choices.json` and `lot2-directed-corners.json`. Pair identity, session, candidate hash, camera subject and timestamps are retained with each run. A clip receives a feature tag only for evidence recorded during its own time window on its camera subject.
