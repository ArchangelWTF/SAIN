$ErrorActionPreference = 'Stop'
$file = Join-Path $PSScriptRoot '../../../SAIN/Classes/Bot/Mover/SAINMoverClass.cs'
$source = Get-Content -Raw -LiteralPath $file
$methods = foreach ($signature in 'internal bool HoldingPostCombatReady', 'private bool WantsPatrolStance()', 'private bool CanSetPatrol()', 'private void UpdateStance(float time)') {
    $member = [regex]::Match($source, '(?ms)^    ' + [regex]::Escape($signature) + '\s*\{.*?^    }')
    if (!$member.Success) { throw "Missing native stance member $signature" }
    $member.Value
}
$generated = Join-Path $PSScriptRoot 'obj/NativeStance.cs'
[void](New-Item -ItemType Directory -Force (Split-Path $generated))
Set-Content -LiteralPath $generated -Encoding utf8 -Value (@('internal partial class Mover {') + $methods + '}')
dotnet run --project (Join-Path $PSScriptRoot 'PostCombatStance.csproj') -c Release
exit $LASTEXITCODE
