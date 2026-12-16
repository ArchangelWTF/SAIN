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
    'internal partial class VisionPath {'
    (Read-Method $path 'private static float CalcPathLengthCreateVisionNodes')
    (Read-Method $path 'private static void GeneratePoints')
    (Read-Method $path 'private void CacheCorners')
    '}'
    'internal partial class Paths {'
    (Read-Method $path 'public bool ShallCalcNewPath')
    (Read-Method $path 'public void Clear')
    (Read-Method $path 'private bool PositionsChanged' $true)
    (Read-Method $path 'private void CachePositions')
    '}'
    'internal partial class SurgeryProbe : MedicalTick {'
    (Read-Method 'Classes/Bot/Medical/BotSurgery.cs' 'public override void ManualUpdate')
    (Read-Method 'Classes/Bot/Medical/BotSurgery.cs' 'public bool CheckCanStartUsingKit')
    '}'
    'internal partial class EnemyProbe {'
    (Read-Method 'Classes/Bot/EnemyClasses/Enemy.cs' 'public static bool IsEnemyActive')
    (Read-Method 'Classes/Bot/EnemyClasses/Enemy.cs' 'public static bool IsEnemyValid')
    (Read-Method 'Classes/Bot/Mover/SAINMoverClass.cs' 'internal Vector3 PathOrigin')
    '}'
    'internal partial class DoorRecoveryScene {'
    (Read-Method 'Classes/Bot/Doors/OpenLeafCarver.cs' 'private static bool SomeoneNear')
    (Read-Method 'Classes/Bot/Doors/OpenLeafCarver.cs' 'internal void Stamp' $true)
    (Read-Method 'Classes/Bot/Doors/OpenLeafCarver.cs' 'internal bool CrossesNewCut')
    (Read-Method 'Classes/Bot/Decision/EnemyDecisionClass.CombatUtility.cs' 'private bool HoldWithoutCover')
    '}'
    'internal partial class EquipmentProbe {'
    (Read-Method 'Classes/Player/Equipment/EquipmentClass.cs' 'internal void OnInventoryChanged')
    (Read-Method 'Classes/Player/Equipment/EquipmentClass.cs' 'public void Update')
    (Read-Method 'Classes/Player/Equipment/EquipmentClass.cs' 'protected void OnWeaponEquiped')
    (Read-Method 'Classes/Player/Equipment/EquipmentClass.cs' 'private void getAllWeapons')
    (Read-Method 'Classes/Player/Equipment/EquipmentClass.cs' 'private void GetCurrentWeaponInfo')
    (Read-Method 'Classes/Player/Equipment/EquipmentClass.cs' 'private void SetCurrentWeaponInfo')
    '}'
    'internal partial class FeedGate {'
    (Read-Method 'Patches/Fixes/TacticalFeedPatch.cs' 'private static void CheckFeed')
    '}'
    'internal partial class EnemyProjectile {'
    (Read-Method 'Classes/Bot/WeaponFunction/Grenades/GrenadeReactionClass.cs' 'private void UpdateDangerGrenade')
    (Read-Method 'Classes/Bot/WeaponFunction/Grenades/GrenadeReactionClass.Gas.cs' 'private bool IgnoreSmoke')
    '}'
    'internal partial class LeanOwner {'
    (Read-Method 'Classes/Bot/Tactics/ContactManeuvers.cs' 'private void SetLean')
    '}'
    'internal partial class VoiceReload : VoiceSubscription {'
    (Read-Method 'Classes/Bot/Talk/EnemyTalkClass.cs' 'protected override void UpdatePresetSettings')
    '}'
    'internal partial class VoiceSubscription {'
    (Read-Method 'Classes/Bot/BotBase.cs' 'public virtual void Init')
    (Read-Method 'Classes/Bot/BotBase.cs' 'public virtual void Dispose')
    '}'
    'internal partial class HearingGate {'
    (Read-Method 'Classes/Bot/Sense/Hearing/HearingAnalysis.cs' 'public bool CheckIfSoundHeard')
    (Read-Method 'Classes/Bot/Sense/Hearing/HearingAnalysis.cs' 'private bool DoIDetectFootsteps')
    '}'
    'internal partial class LightProbe {'
    (Read-Method 'Classes/BotManager/Jobs/FlashlightRaycastJob.cs' 'internal static void AddBeamSamples')
    (Read-Method 'Classes/BotManager/Jobs/FlashlightRaycastJob.cs' 'private static void AddLaserPathPoints')
    (Read-Method 'Classes/Player/LightDetectionClass.cs' 'internal static bool VisibleToObserver' $true)
    '}'
    'internal partial class Rays {'
    (Read-Method 'Types/Jobs/RaycastJob.cs' 'internal static RaycastCommand PathRay')
    '}'
)
# System.Numerics provides equivalent vector math without loading Unity in the test process.
$body = ($methods -join [Environment]::NewLine).Replace('.sqrMagnitude', '.LengthSquared()').Replace('.magnitude', '.Length()').Replace('Vector3.zero','Vector3.Zero').Replace('Position.y', 'Position.Y').Replace('direction.normalized', 'Vector3.Normalize(direction)')
$generated = Join-Path $PSScriptRoot 'obj/NativeMethods.cs'
[void](New-Item -ItemType Directory -Force (Split-Path $generated))
Set-Content -LiteralPath $generated -Encoding utf8 -Value $body
dotnet run --project (Join-Path $PSScriptRoot 'NativeCorrections.csproj') -c Release
exit $LASTEXITCODE
