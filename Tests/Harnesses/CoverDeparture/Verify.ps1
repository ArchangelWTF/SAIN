$ErrorActionPreference = 'Stop'
$file = Join-Path $PSScriptRoot '../../../SAIN/Classes/Bot/Mover/SAINMoverClass.cs'
$source = Get-Content -Raw -LiteralPath $file
$methods = foreach ($signature in 'public bool GoToCoverPoint', 'private bool CanGoToCoverPoint', 'internal void CancelTacticalRoute') {
    $pattern = '(?ms)^    ' + [regex]::Escape($signature) + '\(.*?^    }'
    $method = [regex]::Match($source, $pattern)
    if (!$method.Success) { throw "Cannot find native method $signature" }
    $method.Value
}
$generated = Join-Path $PSScriptRoot 'obj/NativeDeparture.cs'
[void](New-Item -ItemType Directory -Force (Split-Path $generated))
$exposure = Get-Content -Raw (Join-Path $PSScriptRoot '../../../SAIN/Classes/Bot/SAINCoverClass.Exposure.cs')
$keep = [regex]::Match($exposure, '(?ms)^    internal bool CanKeepCover\(.*?^    }')
if (!$keep.Success) { throw 'Cannot find the native cover eligibility check' }
Set-Content -LiteralPath $generated -Encoding utf8 -Value (@('internal partial class Mover {') + $methods + '}' + 'internal partial class Cover {' + $keep.Value + '}')
dotnet run --project (Join-Path $PSScriptRoot 'CoverDeparture.csproj') -c Release
exit $LASTEXITCODE
