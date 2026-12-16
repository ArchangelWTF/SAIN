$ErrorActionPreference = 'Stop'
$controller = Get-Content -Raw (Join-Path $PSScriptRoot '../../../SAIN/Classes/Bot/EnemyControllers/SAINEnemyController.cs')
$methods = foreach ($signature in 'private Enemy FindCloseZombie', 'private Enemy SelectVisibleEnemy') {
    $match = [regex]::Match($controller, '(?ms)^    ' + [regex]::Escape($signature) + '\(.*?^    }')
    if (!$match.Success) { throw "Missing native code: $signature" }
    $match.Value
}
$constants = [regex]::Matches($controller, '(?m)^    private const float ZOMBIE_.*;') | ForEach-Object Value
$generated = Join-Path $PSScriptRoot 'obj/NativeTargets.cs'
[void](New-Item -ItemType Directory -Force (Split-Path $generated))
Set-Content -LiteralPath $generated -Encoding utf8 -Value (@('using System.Collections.Generic; using SAIN.SAINComponent.Classes.EnemyClasses;', 'internal partial class Targets {') + $constants + $methods + '}')
dotnet run --project (Join-Path $PSScriptRoot 'ZombieFights.csproj') -c Release
exit $LASTEXITCODE
