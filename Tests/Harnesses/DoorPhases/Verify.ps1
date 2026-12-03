$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$door = Join-Path $root 'SAIN/Classes/Bot/Tactics'
$declaration = Get-Content -Raw -LiteralPath (Join-Path $door 'DoorTacticClass.Phases.cs')
$execution = Get-Content -Raw -LiteralPath (Join-Path $door 'DoorTacticClass.Execution.cs')
$enum = [regex]::Match($declaration, 'public enum EStep\s*\{(?<values>[^}]+)\}')
if (!$enum.Success) { throw 'Door step declaration not found' }
$steps = $enum.Groups['values'].Value.Split(',') | ForEach-Object { $_.Trim() } | Where-Object { $_ -and $_ -ne 'None' }
$body = [regex]::Match($execution, '(?s)switch \(s\.Step\)\s*\{(?<cases>.*?)\r?\n        \}').Groups['cases'].Value
$cases = [regex]::Matches($body, 'case EStep\.(\w+):') | ForEach-Object { $_.Groups[1].Value }
$difference = Compare-Object ($steps | Sort-Object) ($cases | Sort-Object)
if ($difference) { throw "Missing or unexpected door movement handlers: $($difference.InputObject -join ', ')" }
Write-Output "All $($steps.Count) non-idle door phases have an execution branch."
exit 0
