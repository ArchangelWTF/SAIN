param([string]$SptRoot = 'C:/Games/SPT-4.1',
      [string]$Client = (Join-Path $PSScriptRoot '../../../Build/BepInEx/plugins/SAIN/SAIN.dll'),
      [string]$Preset = (Join-Path $SptRoot 'SPT_Runtime/user/mods/Solarint-SAIN-ServerMod/Presets/Twitch Players.json'))
$ErrorActionPreference = 'Stop'
dotnet run --project $PSScriptRoot -c Release -- $SptRoot $Client $Preset
exit $LASTEXITCODE
