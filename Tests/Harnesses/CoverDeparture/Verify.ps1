$ErrorActionPreference = 'Stop'
$file = Join-Path $PSScriptRoot '../../../SAIN/Classes/Bot/Mover/SAINMoverClass.cs'
$source = Get-Content -Raw -LiteralPath $file
$methods = foreach ($signature in 'public bool GoToCoverPoint', 'private static bool CanGoToCoverPoint') {
    $pattern = '(?ms)^    ' + [regex]::Escape($signature) + '\(.*?^    }'
    $method = [regex]::Match($source, $pattern)
    if (!$method.Success) { throw "Cannot find native method $signature" }
    $method.Value
}
$generated = Join-Path $PSScriptRoot 'obj/NativeDeparture.cs'
[void](New-Item -ItemType Directory -Force (Split-Path $generated))
Set-Content -LiteralPath $generated -Encoding utf8 -Value (@('internal partial class Mover {') + $methods + '}')
dotnet run --project (Join-Path $PSScriptRoot 'CoverDeparture.csproj') -c Release
exit $LASTEXITCODE
