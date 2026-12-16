$ErrorActionPreference = 'Stop'
$file = Join-Path $PSScriptRoot '../../../SAIN/Classes/Bot/WeaponFunction/AimDownSightsController.cs'
$source = Get-Content -Raw -LiteralPath $file
$methods = foreach ($signature in 'public override void ManualUpdate', 'public void SetADS') {
    $match = [regex]::Match($source, '(?ms)^    ' + [regex]::Escape($signature) + '\(.*?^    }')
    if (!$match.Success) { throw "Cannot find native method $signature" }
    $match.Value
}
$generated = Join-Path $PSScriptRoot 'obj/NativeAds.cs'
[void](New-Item -ItemType Directory -Force (Split-Path $generated))
Set-Content -LiteralPath $generated -Encoding utf8 -Value (@(
    'using EFT; using UnityEngine; namespace SAIN.SAINComponent.Classes.WeaponFunction;'
    'public partial class AimDownSightsController {'
) + $methods + '}')
dotnet run --project (Join-Path $PSScriptRoot 'TravelAimController.csproj') -c Release
exit $LASTEXITCODE
