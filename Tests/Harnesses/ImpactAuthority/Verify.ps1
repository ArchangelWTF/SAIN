$ErrorActionPreference = 'Stop'
dotnet build (Join-Path $PSScriptRoot 'ImpactAuthority.csproj') -c Release --nologo -v:q
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$dll = Join-Path $PSScriptRoot 'bin/Release/net9.0/ImpactAuthority.dll'
foreach ($scenario in @('solo', 'off', 'host', 'client', 'unknown-fika', 'orbit', 'questing', 'standalone', 'missing-api', 'throws')) {
    dotnet $dll $scenario
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    Write-Output "PASS $scenario"
}
