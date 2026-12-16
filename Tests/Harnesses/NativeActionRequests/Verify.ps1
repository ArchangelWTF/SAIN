$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    python -B Generate.py
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    dotnet run --project NativeActionRequests.csproj -c Release
    exit $LASTEXITCODE
} finally { Pop-Location }
