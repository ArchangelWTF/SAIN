# Regenerate the COMET score reference

The unit suite reads 64 checked-in scenarios with nine expected scores each. The generator runs the original COMET scoring code. The reference assembly was built from COMET commit `f0ae3d8a3f87ddc522071794ea1acd03afc4a0b1`. Its SHA-256 is `abfc0ff146d408d4aea76dc269af55717a906ecf5c0fea4dfff1ccc247465119`.

From the SAIN checkout, pass the location of that COMET test DLL and a fresh output file.

```powershell
dotnet run --project Tests/Reference/CombatScores -c Release -p:CometTestAssembly=C:/path/to/Comet.Tests.dll -- "$env:TEMP/comet-scores.tsv"
Compare-Object (Get-Content Tests/Unit/TacticalDecisions/comet-scores.tsv) (Get-Content "$env:TEMP/comet-scores.tsv")
```

An empty comparison means all expected values match the reference. The normal SAIN suite runs from the checked-in table.
