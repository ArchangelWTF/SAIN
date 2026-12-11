param([string]$SptRoot = 'C:/Games/SPT-4.1',
      [string]$SainAssembly = (Join-Path $PSScriptRoot '../../../Build/BepInEx/plugins/SAIN/SAIN.dll'))
$ErrorActionPreference = 'Stop'
dotnet build (Join-Path $PSScriptRoot 'BotFrameTiming.csproj') -c Release -v:q "-p:SptRoot=$SptRoot"
if ($LASTEXITCODE) { exit $LASTEXITCODE }
& (Join-Path $PSScriptRoot 'bin/Release/net48/BotFrameTiming.exe') $SptRoot $SainAssembly
exit $LASTEXITCODE
