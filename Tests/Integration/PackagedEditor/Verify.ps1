param([Parameter(Mandatory)][string]$FikaCore)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path "$PSScriptRoot/../../..").Path
$runner = "$repo/Tests/Unit/TacticalEditorView"
dotnet build "$runner/TacticalEditorView.csproj" -c Release -p:SptVersion=4.1.6 -v:q
if ($LASTEXITCODE) { exit $LASTEXITCODE }
# Each process loads the actual packaged Razor assembly. No live profile or server is opened.
$sandboxRoot = [IO.Directory]::CreateTempSubdirectory('sain-package-editor-').FullName
try {
    foreach ($mode in 'Solo','Fika') {
        $install = Join-Path $sandboxRoot $mode
        $server = Join-Path $install 'SPT_Runtime/user/mods/Solarint-SAIN-ServerMod'
        [void][IO.Directory]::CreateDirectory($server)
        Copy-Item "$runner/bin/Release/net10.0/*" $server -Recurse -Force
        Copy-Item "$repo/Build/SPT_Runtime/user/mods/Solarint-SAIN-ServerMod/*" $server -Recurse -Force
        Copy-Item "$repo/Build/BepInEx" $install -Recurse
        $arguments = @('--installed')
        if ($mode -eq 'Fika') {
            $folder = [IO.Directory]::CreateDirectory("$install/BepInEx/plugins/Fika")
            Copy-Item -LiteralPath $FikaCore -Destination $folder.FullName
            $arguments += '--fika'
        }
        dotnet "$server/TacticalEditorView.dll" @arguments
        if ($LASTEXITCODE) { exit $LASTEXITCODE }
    }
} finally {
    $base = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([IO.Path]::DirectorySeparatorChar)
    $target = [IO.Path]::GetFullPath($sandboxRoot)
    if ([IO.Path]::GetDirectoryName($target) -eq $base -and [IO.Path]::GetFileName($target).StartsWith('sain-package-editor-')) {
        Remove-Item -LiteralPath $target -Recurse -Force
    }
}
