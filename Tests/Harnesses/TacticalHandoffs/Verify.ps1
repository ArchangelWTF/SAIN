$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try {
    python -B Generate.py
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
    dotnet run --project TacticalHandoffs.csproj -c Release
    exit $LASTEXITCODE
} finally { Pop-Location }
