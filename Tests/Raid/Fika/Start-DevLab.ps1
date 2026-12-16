$ErrorActionPreference = 'Stop'
$lab = 'C:\Games\SPT-Fika-DEV'
$marker = Get-Content -LiteralPath (Join-Path $lab 'dev-lab.json') -Raw | ConvertFrom-Json
if ($marker.profile -ne 'DEV' -or $marker.port -ne 6979) { throw 'Expected the isolated DEV lab' }
$runtime = Join-Path $lab 'Observer\SPT_Runtime'
$apps = @((Join-Path $runtime 'SPT.Server.exe'), (Join-Path $lab 'Observer\EscapeFromTarkov.exe'), (Join-Path $lab 'Headless\EscapeFromTarkov.exe'))
if (Get-Process -Name 'SPT.Server','EscapeFromTarkov' -ErrorAction SilentlyContinue | Where-Object { $_.Path -in $apps }) { throw 'A DEV process is already running' }
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$session = 'C:\Games\SPT-Fika-DEV\session'
if (Test-Path -LiteralPath $session) {
    if ((Resolve-Path -LiteralPath $session).Path -ne $session -or (Get-Item -LiteralPath $session).Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) { throw 'Unexpected evidence directory' }
    Rename-Item -LiteralPath $session -NewName ('session-'+$stamp)
}
New-Item -ItemType Directory -Path $session | Out-Null
$backend = Start-Process -FilePath $apps[0] -WorkingDirectory $runtime -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $lab ("server-"+$stamp+".stdout.log")) -RedirectStandardError (Join-Path $lab ("server-"+$stamp+".stderr.log"))
Set-Content -LiteralPath (Join-Path $lab 'server.pid') -Value $backend.Id
$deadline = (Get-Date).AddSeconds(65)
do {
    Start-Sleep -Seconds 1
    $bound = Get-NetTCPConnection -LocalPort 6979 -State Listen -ErrorAction SilentlyContinue | Where-Object OwningProcess -eq $backend.Id
} until ($bound -or $backend.HasExited -or (Get-Date) -gt $deadline)
if (!$bound) { throw 'DEV backend failed to bind' }
foreach ($role in 'Observer','Headless') {
    $game=Join-Path $lab $role
    $dll=Join-Path $PSScriptRoot 'bin\Release\netstandard2.1\SainFikaDevTrial.dll'
    $plugins=Join-Path $game 'BepInEx\plugins\SainFikaDevTrial'
    New-Item -ItemType Directory -Path $plugins -Force | Out-Null
    Copy-Item -LiteralPath $dll -Destination $plugins -Force
    $pattern=if ($role -eq 'Observer') { 'DEV' } else { 'headless_*' }
    $profiles=@(Get-ChildItem (Join-Path $runtime 'user\profiles') -Filter '*.json' | Where-Object { (Get-Content $_.FullName -Raw | ConvertFrom-Json).characters.pmc.Info.Nickname -like $pattern })
    if ($profiles.Count -ne 1) { throw "Expected one $role profile" }
    $opts=if ($role -eq 'Observer') { '-screen-fullscreen 0 -screen-width 1920 -screen-height 1080' } else { '-batchmode -nographics' }
    $argsText="-token=$($profiles[0].BaseName) -config={'BackendUrl':'https://127.0.0.1:6979','Version':'live'} -logFile DEV-Unity.log $opts"
    $process=Start-Process -FilePath (Join-Path $game 'EscapeFromTarkov.exe') -ArgumentList $argsText -WorkingDirectory $game -WindowStyle Hidden -PassThru
    Set-Content -LiteralPath (Join-Path $lab ($role+'.pid')) -Value $process.Id
    $deadline=(Get-Date).AddSeconds(75)
    do {
        Start-Sleep -Seconds 1
        $entries=Get-Content -LiteralPath (Join-Path $session ($role+'.jsonl')) -Tail 10 -ErrorAction SilentlyContinue
        $started=$entries -match ('"pid":'+$process.Id+'}')
    } until ($started -or $process.HasExited -or (Get-Date) -gt $deadline)
    if (!$started) { throw "Unity did not initialize the $role fixture" }
}
