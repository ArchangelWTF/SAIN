param([string]$Assembly)
$ErrorActionPreference = 'Stop'
if (-not $Assembly) {
    dotnet build (Join-Path $PSScriptRoot '../../../SAIN/SAIN.csproj') -c Release -v:q
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
    $Assembly = Join-Path $PSScriptRoot '../../../Build/BepInEx/plugins/SAIN/SAIN.dll'
}
dotnet run --project (Join-Path $PSScriptRoot 'ContactBindings.csproj') -c Release -- $Assembly
exit $LASTEXITCODE
