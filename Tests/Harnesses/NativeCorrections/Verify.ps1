$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../../../SAIN'
function Read-Method([string]$file, [string]$signature, [bool]$expression = $false) {
    $source = Get-Content -Raw -LiteralPath (Join-Path $root $file)
    $end = if ($expression) { '.*?;' } else { '.*?^    }' }
    $match = [regex]::Match($source, '(?ms)^    ' + [regex]::Escape($signature) + '\(' + $end)
    if (!$match.Success) { throw "Missing native code: $signature in $file" }
    return $match.Value
}
$path = 'Classes/Bot/EnemyClasses/Path/SAINEnemyPath.cs'
$methods = @(
    'using Vector3 = System.Numerics.Vector3;'
    'internal static partial class SceneSegments {'
    (Read-Method 'Helpers/Vector.cs' 'internal static Vector3 DangerPoints')
    '}'
    'internal partial class Edge {'
    (Read-Method 'Models/PlayerData/PlayerNavData.cs' 'internal void UpdateSampleEdge')
    '}'
    'internal partial class Impact {'
    (Read-Method 'Classes/Bot/Sense/Hearing/HearingInput.cs' 'public override void Init')
    (Read-Method 'Classes/Bot/Sense/Hearing/HearingInput.cs' 'public override void Dispose')
    '}'
    'internal partial class Doors {'
    (Read-Method 'Classes/PlayerManager/Doors/DoorHandler.cs' 'internal bool IsDoorCover')
    '}'
    'internal partial class Wounds {'
    (Read-Method 'Classes/Bot/Talk/EnemyTalkClass.cs' 'private bool ShallFakeDeath')
    (Read-Method 'Classes/Bot/Talk/EnemyTalkClass.cs' 'private bool SeriouslyWounded' $true)
    (Read-Method 'Classes/Bot/Talk/EnemyTalkClass.cs' 'private void OnWoundChanged')
    '}'
    'internal partial class Paths {'
    (Read-Method $path 'public bool ShallCalcNewPath')
    (Read-Method $path 'public void Clear')
    (Read-Method $path 'private bool PositionsChanged' $true)
    (Read-Method $path 'private void CachePositions')
    '}'
    'internal partial class Rays {'
    (Read-Method 'Types/Jobs/RaycastJob.cs' 'private static RaycastCommand PathRay')
    '}'
)
# System.Numerics provides equivalent vector math without loading Unity in the test process.
$body = ($methods -join [Environment]::NewLine).Replace('.sqrMagnitude', '.LengthSquared()').Replace('.magnitude', '.Length()').Replace('Vector3.zero','Vector3.Zero')
$generated = Join-Path $PSScriptRoot 'obj/NativeMethods.cs'
[void](New-Item -ItemType Directory -Force (Split-Path $generated))
Set-Content -LiteralPath $generated -Encoding utf8 -Value $body
dotnet run --project (Join-Path $PSScriptRoot 'NativeCorrections.csproj') -c Release
exit $LASTEXITCODE
