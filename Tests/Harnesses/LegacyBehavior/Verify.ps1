$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../../../SAIN'
function Read-Method([string]$file, [string]$signature, [bool]$expression = $false) {
    $source = Get-Content -Raw -LiteralPath (Join-Path $root $file)
    $end = if ($expression) { '.*?;' } else { '.*?^    }' }
    $match = [regex]::Match($source, '(?ms)^    ' + [regex]::Escape($signature) + '\(' + $end)
    if (!$match.Success) { throw "Missing native code: $signature in $file" }
    return $match.Value
}
$bot = 'Classes/Bot'
$rush = 'Layers/Combat/Solo/RushEnemyAction.cs'
$methods = @(
    'using SAIN.Preset.Shared.Enums;'
    'using SAIN.Preset.Shared.GlobalSettings.Categories;'
    'internal partial class Scene {'
    (Read-Method "$bot/Decision/EnemyDecisionClass.cs" 'private bool shallShiftCover')
    (Read-Method "$bot/WeaponFunction/Grenades/GrenadeThrowDecider.cs" 'private bool CanThrowAtEnemy')
    (Read-Method "$bot/SAINCoverClass.cs" 'public bool TrySetProneConditional')
    (Read-Method "$bot/Mover/BotPathData.cs" 'private bool CheckStuck')
    (Read-Method "$bot/Mover/BotPathData.cs" 'private EBotSprintStatus GetSprintStatus')
    (Read-Method $rush 'private void TryRushJump')
    (Read-Method $rush 'private void checkJumpEnemyInSight')
    (Read-Method "$bot/Sense/Hearing/HearingInput.cs" 'private void ProcessSoundReactions')
    (Read-Method "$bot/Sense/Hearing/HearingInput.cs" 'private void ProcessImpacts')
    (Read-Method "$bot/Sense/Hearing/HearingDispersion.cs" 'public Vector3 CalcRandomizedPosition')
    'internal sealed partial class AISoundData {'
    (Read-Method 'Classes/Player/AISoundData.cs' 'internal readonly bool HasArrived' $true).Replace('readonly bool', 'bool')
    '}'
    '}'
)
$generated = Join-Path $PSScriptRoot 'obj/NativeMethods.cs'
[void](New-Item -ItemType Directory -Force (Split-Path $generated))
Set-Content -LiteralPath $generated -Encoding utf8 -Value $methods
dotnet run --project $PSScriptRoot -c Release
exit $LASTEXITCODE
