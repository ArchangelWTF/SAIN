$ErrorActionPreference = 'Stop'
$source = Get-Content -Raw (Join-Path $PSScriptRoot '../../../SAIN/Classes/Bot/Tactics/SquadCombatClass.cs')
$members = foreach ($name in 'ManeuverPlan','WithinContactRange','TryManeuver','AssessManeuver','FlankScore','TickManeuver','OnFlankerEnded','FinishPlan') {
    $method = [regex]::Match($source, "(?ms)^    private [^\r\n]*\b$name\b(?:\([^\r\n]*\))?\r?\n    \{.*?^    }")
    if (!$method.Success) { throw "Missing $name" }
    $method.Value
}
$generated = Join-Path $PSScriptRoot 'obj/Production.cs'
[void](New-Item -ItemType Directory -Force (Split-Path $generated))
Set-Content -LiteralPath $generated -Value ("using SAIN.SAINComponent.Classes.Tactics;`npartial class Actions {`n" + ($members -join "`n") + "`n}") -Encoding utf8
dotnet run --project (Join-Path $PSScriptRoot 'ManeuverRoster.csproj') -c Release
exit $LASTEXITCODE
