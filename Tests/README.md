# SAIN tests

Keep test projects and their supporting files under this directory. When adding a test, use the location that fits what it exercises.

| Location | Contents |
| --- | --- |
| `Unit/<project>/` | Tests for individual rules, decisions and regressions. |
| `Harnesses/<scenario>/` | Executable harnesses that exercise a scenario outside a live raid. |
| `Raid/<scenario>/` | In-game scenario setup, observations and assertions. |
| `Fixtures/` | Small, reproducible inputs shared by multiple tests. A fixture used by only one suite can live next to that suite. |

Add the command to run each suite in its project directory. For a raid scenario, also record the setup conditions and what the observer must see for a pass.
Use `Artifacts/` for generated results, clips and full journals.
