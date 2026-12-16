param([string]$SptVersion = '4.1.6')
$ErrorActionPreference = 'Stop'

foreach ($section in 'Unit', 'Harnesses') {
    $projects = Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot $section) -Directory | Sort-Object Name
    foreach ($project in $projects) {
        $runner = Join-Path $project.FullName 'Verify.ps1'
        if (Test-Path -LiteralPath $runner) {
            & $runner
        } else {
            $projectFile = Join-Path $project.FullName ($project.Name + '.csproj')
            dotnet run --project $projectFile -c Release "-p:SptVersion=$SptVersion" -p:BuildInParallel=false
        }
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }
}

$readers = Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'Raid') -Directory | Sort-Object Name
foreach ($reader in $readers) {
    if (Get-ChildItem -LiteralPath $reader.FullName -Filter 'test_*.py' -File) {
        python -B -m unittest discover -s $reader.FullName
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }
}
