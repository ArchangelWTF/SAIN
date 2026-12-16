$ErrorActionPreference = 'Stop'
$file = Join-Path $PSScriptRoot '../../../SAIN/Classes/Bot/WeaponFunction/SAINBotSuppressClass.cs'
$source = Get-Content -Raw -LiteralPath $file
$method = [regex]::Match($source, '(?ms)^    public static float CalcAmmoRatio\(BotOwner botowner, out int currentAmmoCount\).*?^    }.*?^    }')
if (-not $method.Success) { throw 'Cannot find the native ammo reader' }
# Each consuming tactic must use the tested magazine/chamber measurement.
$client = Join-Path $PSScriptRoot '../../../SAIN'
$uses = @(
    @('Classes/Bot/Tactics/DoorTacticClass.Planning.cs', 'CalcAmmoRatio'), # S02
    @('Classes/Bot/Tactics/SquadCombatClass.cs', 'CalcAmmoRatio'), # S03/S06
    @('Classes/Bot/Tactics/ContactManeuvers.Approach.cs', 'ReadPrefireOpportunity(_prefireConfig, loaded, capacity,'), # M05
    @('Classes/Bot/Tactics/ContactManeuvers.Approach.cs', 'f.Ammo=loaded; f.Capacity=capacity;'), # M06
    @('Classes/Bot/Tactics/ContactManeuvers.Cover.cs', 'f.AmmoRatio=SAINBotSuppressClass.CalcAmmoRatio'), # M14
    @('Layers/AfterContactLayer.cs', 'AfterContactWindow.Reload(loaded, capacity)') # H04
)
foreach ($use in $uses) {
    $caller = (Get-Content -Raw -LiteralPath (Join-Path $client $use[0])) -replace '\s', ''
    if (!$caller.Contains(($use[1] -replace '\s', '')) -or $caller.Contains('.MaxBulletCount')) { throw "Ammo consumer drift in $($use[0])" }
}
$generated = Join-Path $PSScriptRoot 'obj/AmmoReader.cs'
[void](New-Item -ItemType Directory -Force (Split-Path $generated))
Set-Content -LiteralPath $generated -Value ("internal static class Reader {" + $method.Value + "}") -Encoding utf8
dotnet run --project (Join-Path $PSScriptRoot 'WeaponAmmunition.csproj') -c Release
exit $LASTEXITCODE
