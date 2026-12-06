$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    python -B Generate.py
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
    dotnet run --project TacticalArbitration.csproj -c Release
    exit $LASTEXITCODE
} finally { Pop-Location }
