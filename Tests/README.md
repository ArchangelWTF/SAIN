# SAIN tests

Keep test projects and their supporting files under this directory. When adding a test, use the location that fits what it exercises.

Run `./Tests/Verify.ps1` from the checkout to execute every local unit project, scenario harness and raid evidence reader test. It uses .NET and Python. Live raids are launched separately with the DEV test installation.

| Location | Contents |
| --- | --- |
| `Unit/<project>/` | Tests for individual rules, decisions and regressions. |
| `Harnesses/<scenario>/` | Executable harnesses that exercise a scenario outside a live raid. |
| `Raid/<scenario>/` | In-game scenario setup, observations and assertions. |
| `Fixtures/` | Small, reproducible inputs shared by multiple tests. A fixture used by only one suite can live next to that suite. |

Add the command to run each suite in its project directory. For a raid scenario, also record the setup conditions and what the observer must see for a pass.
Use `Artifacts/` for generated results, clips and full journals.

For ported features, define the intended outcome before comparing implementations. For a live tactic, record both the opportunity and the action the bot actually completed. Use COMET and the zzap fork as historical comparisons when behavior differs, and document any intentional divergence alongside the raid evidence.
