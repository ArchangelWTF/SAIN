# Reproduce the COMET target choices

A07 uses three known contacts per scenario. The input varies their distances, visibility, recent actions and the bot's current target. The checked-in file records the choice made by COMET in each of the 1,024 scenarios. A dash means COMET left target selection to SAIN.

The reference was built with COMET test assembly SHA-256 `abfc0ff146d408d4aea76dc269af55717a906ecf5c0fea4dfff1ccc247465119`. From the SAIN checkout, pass the DLL path and write the generated choices to a temporary file.

```powershell
dotnet run --project Tests/Reference/ThreatSelection -c Release -p:CometTestAssembly=C:/path/to/Comet.Tests.dll -- "$env:TEMP/comet-targets.txt"
Compare-Object (Get-Content Tests/Unit/TacticalDecisions/comet-targets.txt) (Get-Content "$env:TEMP/comet-targets.txt")
```

An empty comparison means all choices match. To verify the current port against this file, run `dotnet run --project Tests/Unit/TacticalDecisions -c Release`. That suite also checks how long the bot keeps a target across successive decisions.
