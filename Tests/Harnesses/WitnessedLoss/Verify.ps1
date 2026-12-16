$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../../../SAIN'
$src = Get-Content -Raw (Join-Path $root 'Classes/Bot/Decision/EnemyDecisionClass.Encounter.cs')
$fields = [regex]::Match($src, '(?ms)^    private HashSet<string> _witnessedCasualties;.*?internal Vector3\? LossWatchPoint [^\r\n]+').Value
$methods = foreach ($name in 'WitnessLoss','TryReactToLoss') {
  $m=[regex]::Match($src,"(?ms)^    (?:private|internal) [^\r\n]*\b$name\([^\r\n]*\)\r?\n    \{.*?^    }")
  if (!$m.Success){throw "Missing $name"}
  $m.Value
}
$dispatcher = Get-Content -Raw (Join-Path $root 'Classes/BotManager/Squad.cs')
$notify = [regex]::Match($dispatcher,'(?ms)^        int survivors = 0;.*?WitnessLoss\(player, lastAggressor, survivors\);.*?^        }').Value
if (!$fields -or !$notify){throw 'Missing squad dispatch or reaction state'}
$out=Join-Path $PSScriptRoot 'obj/Production.cs'
[void](New-Item -ItemType Directory -Force (Split-Path $out))
Set-Content $out ("using System.Runtime.CompilerServices;`npartial class Decisions {`n"+$fields+"`n"+($methods -join "`n")+"`n}`npartial class Squad { public void Notify(Player player,IPlayer lastAggressor){`n"+$notify+"`n}}") -Encoding utf8
dotnet run --project (Join-Path $PSScriptRoot 'WitnessedLoss.csproj') -c Release
exit $LASTEXITCODE
