$ErrorActionPreference = 'Stop'
$file = Join-Path $PSScriptRoot '../../../SAIN/Classes/Bot/WeaponFunction/SAINBotSuppressClass.cs'
$source = Get-Content -Raw -LiteralPath $file
$method = [regex]::Match($source, '(?ms)^    public static float CalcAmmoRatio\(BotOwner botowner, out int currentAmmoCount\).*?^    }')
if (-not $method.Success) { throw 'Cannot find the native ammo reader' }
$generated = Join-Path $PSScriptRoot 'obj/AmmoReader.cs'
[void](New-Item -ItemType Directory -Force (Split-Path $generated))
Set-Content -LiteralPath $generated -Value ("internal static class Reader {" + $method.Value + "}") -Encoding utf8
dotnet run --project (Join-Path $PSScriptRoot 'WeaponAmmunition.csproj') -c Release
exit $LASTEXITCODE
