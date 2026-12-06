$ErrorActionPreference="Stop"
$root=Join-Path $PSScriptRoot "../../../SAIN/Classes/Coverfinder"
$source=(Get-Content -Raw (Join-Path $root "CoverPoint.cs"))
$matchesFound=[regex]::Matches($source,'(?ms)^    public bool Spotted\s*\{.*?^    }')
$duration=[regex]::Match((Get-Content -Raw (Join-Path $root "SpottedCoverPoint.cs")),'public const float SPOTTED_PERIOD = [^;]+;')
if (!$matchesFound.Count -or !$duration.Success) {throw "Spotted contract missing"}
$dir=Join-Path $PSScriptRoot "obj"
[void](New-Item $dir -ItemType Directory -Force)
@("using UnityEngine;", "namespace SAIN.SAINComponent.SubComponents.CoverFinder;", "internal static class SpottedCoverPoint {", $duration.Value,"}", "internal partial class CoverPoint {", $matchesFound[-1].Value,"}") | Set-Content (Join-Path $dir "Spotted.cs")
dotnet run --project $PSScriptRoot -c Release
exit $LASTEXITCODE
