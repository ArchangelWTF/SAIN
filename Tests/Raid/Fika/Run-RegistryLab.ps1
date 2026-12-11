$ErrorActionPreference='Stop'
$root='C:\Games\SPT-Fika-DEV'
$solo=Join-Path $root 'SoloQB\EscapeFromTarkov.exe'
$end=(Get-Date).AddMinutes(30)
while(Get-Process -Name EscapeFromTarkov -EA SilentlyContinue | Where-Object Path -eq $solo) {
  if ((Get-Date) -gt $end) {throw 'Solo raid still running'}
  Start-Sleep -Seconds 3
}
$tools=$PSScriptRoot
$marker=Join-Path $root 'registry-network.enabled'
if(Test-Path $marker) {throw 'Fika trial in progress'}
[IO.File]::WriteAllText($marker,'registry-dec11')
try {
  & (Join-Path $tools 'Start-DevLab.ps1')
  python -B -u (Join-Path $tools 'ready.py')
  if ($LASTEXITCODE) {throw 'Fika DEV menu unavailable'}
  python -B -u (Join-Path $tools 'run_registry.py')
  if ($LASTEXITCODE) {throw 'Fika DEV encounter incomplete'}
} finally {
  try { & (Join-Path $tools 'Stop-DevLab.ps1') } finally {Remove-Item -LiteralPath $marker}
}
