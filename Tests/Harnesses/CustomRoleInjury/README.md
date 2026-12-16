# Custom role injury harness

Run `dotnet run --project Tests/Harnesses/CustomRoleInjury` in the repository root with .NET 10.

The harness compiles the production injury entry point and the custom-role handler against small game doubles. Each registered-brain form exercises the hostile group fallback, repeated injuries, the personal danger report, the under-fire position and the native hit count. Controls cover unregistered roles, an existing active enemy, the option, distant-hit precedence, a denied integration guard and unavailable or non-hostile shooters. The separate A15 and host checks exercise those guards themselves.

The injury response came from R_F's SAIN zzap, with the custom-role scope and personal report defined by COMET's `Client/ImpactReactionAdapter.cs`. COMET's `Tests/ExplosionHarness` supplies the pre-port behavior reference.
