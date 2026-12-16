param([Parameter(Mandatory)][string]$WinterAssembly,[string]$SptRoot="C:/Games/SPT-4.1")
$ErrorActionPreference="Stop"
dotnet build (Join-Path $PSScriptRoot "WinterAudio.csproj") -c Release -v:q "-p:SptRoot=$SptRoot"
if ($LASTEXITCODE) { exit $LASTEXITCODE }
& (Join-Path $PSScriptRoot "bin/Release/net48/WinterAudio.exe") $SptRoot (Join-Path $PSScriptRoot "../../../Build/BepInEx/plugins/SAIN/SAIN.dll") $WinterAssembly
exit $LASTEXITCODE
