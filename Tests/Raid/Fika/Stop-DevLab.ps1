$ErrorActionPreference = 'Stop'
$lab = 'C:\Games\SPT-Fika-DEV'
$marker = Get-Content -LiteralPath (Join-Path $lab 'dev-lab.json') -Raw | ConvertFrom-Json
if ($marker.port -ne 6979 -or $marker.profile -ne 'DEV') { throw 'Unexpected installation' }
$clients=@()
foreach ($role in 'Observer','Headless') {
    $pidPath=Join-Path $lab ($role+'.pid')
    if (!(Test-Path -LiteralPath $pidPath)) { continue }
    $client=Get-Process -Id ([int](Get-Content $pidPath)) -ErrorAction SilentlyContinue
    if (!$client) { continue }
    if ($client.Path -ne (Join-Path $lab ($role+'\EscapeFromTarkov.exe'))) { throw "PID for $role was reused" }
    python -B (Join-Path $PSScriptRoot 'command.py') $role quit
    if ($LASTEXITCODE) { throw "Could not signal $role" }
    $clients+=$client
}
$deadline=(Get-Date).AddSeconds(18)
while (@($clients | Where-Object { !$_.HasExited }).Count -and (Get-Date) -lt $deadline) { Start-Sleep -Seconds 1 }
foreach ($client in $clients) { if (!$client.HasExited) { Stop-Process -InputObject $client } }
$serverFile=Join-Path $lab 'server.pid'
if (Test-Path -LiteralPath $serverFile) {
    $server=Get-Process -Id ([int](Get-Content $serverFile)) -ErrorAction SilentlyContinue
    if ($server) {
        if ($server.Path -ne (Join-Path $lab 'Observer\SPT_Runtime\SPT.Server.exe')) { throw 'DEV backend PID was reused' }
        Stop-Process -InputObject $server
    }
}
