using SAIN.Preset.Shared.BotSettings.SAINSettings;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.GlobalSettings.Categories;
using SAIN.Preset.Shared.Personalities.BasePersonality.Categories;

// Only the surrounding game state is simulated. Verify.ps1 links the production methods.
internal partial class Scene
{
    private static class Time { public static float time { get; set; } = 10f; }
    private static class Logger { public static bool DebugEnabled => false; public static void LogDebug(string text) { } }
    private DiagnosticJournalStub DiagnosticJournal => null;
    private string ProfileId => "observer";
    private Scene Bot => this;
    private Scene Info => this;
    private Scene Decision => this;
    private Scene Suppression => this;
    private Scene Mover => this;
    private Scene Cover => this;
    private Scene DoorOpener => this;
    private bool detour;
    private const float STATIONARY_DISTANCE = .1f;
    private Vector3 _lastStuckPosition;
    private bool TryWalkRoundLeaf(Scene path, float time) => detour;
    private Scene Prone => this;
    private Scene Player => this;
    private readonly SAINSettingsClass FileSettings = new();
    private readonly (PersonalityCoverSettings Cover, PersonalityRushSettings Rush) PersonalitySettings = (new(), new());
    private static class GlobalSettingsClass
    {
        public static GlobalSettingsClassStub Instance { get; } = new();
        public class GlobalSettingsClassStub { public MoveSettings Move = new(); public HearingSettings Hearing = new(); }
    }
    public class Enemy
    {
        public bool Seen { get; set; } = true;
        public bool IsVisible { get; set; }
        public bool InLineOfSight => false;
        public float TimeSinceSeen { get; set; }
        public float TimeSinceLastKnownUpdated => TimeSinceSeen;
        public Enemy KnownPlaces => this;
        public EnemyPlace LastKnownPlace { get; set; } = new();
        public float DistanceToBot => 15;
        public string EnemyProfileId => "source";
        public Vector3 EnemyPosition => default;
    }
    private bool _canThrowAtVisEnemies;
    private const float _maxTimeSinceUpdatedCanThrow = 12f, _maxEnemyDistToCheckThrow = 40f, _minEnemyDistToThrow = 8f;
    private bool IsSuppressed => false;
    private bool IsHeavySuppressed => true;
    private bool ShallProneHide(Enemy _) => true;
    private void SetProne(bool value) => prone = value;
    private bool prone;
    private ESelfActionType CurrentSelfDecision;
    private bool ContinueShiftCover() => false;
    private bool WaitForShiftCandidate() => false;
    private object CoverInUse => this;
    private List<object> CoverPoints => [];
    private const float ShiftCoverChangeDecisionTime = 3, ShiftCoverTimeSinceSeen = 4,
        ShiftCoverTimeSinceEnemyCreated = 5, ShiftCoverNoEnemyResetTime = 6, ShiftCoverNewCoverTime = 10, ShiftCoverResetTime = 15;
    private float TimeForNewShift, ShiftResetTimer, _nextShiftDiagnostic, TimeSinceChangeDecision = 10;

    private static class TacticalPresetPermissions { public static bool Jump => true; }
    private static class EFTMath { public static bool RandomBool(float chance) => chance >= 100; }
    private bool _shallBunnyHop, _jumpedThisRush, _shallTryJump = true;
    private float TryJumpTimer;
    private Scene ActiveContactMotion() => null;
    private bool NativeRushJump() => TryJump();
    private bool blocked;
    private int jumps;
    private bool TryJump() { if (blocked) return false; jumps++; return true; }
    private void TryVault() { }
    private bool obstruction;
    private bool CheckObjectInWay(Vector3 p, Vector3 dir, float a, float b, float c) => obstruction;
    private bool PathRecalcRequested;
    private float _lastCheckStuckTime, _timeNotMoving = -1;
    private record BotPathCorner(float TimeStarted = 0);
    private record MoveData(float Dot = 1, float SqrMagnitude = 9)
    {
        public Vector3 CornerDirectionFromBot => default;
        public Vector3 CornerDirectionFromBotNormal => default;
    }
    private MoveData _lastCheckedMoveData = new(), CurrentCornerMoveData = new();
    private Vector3 BotPosition() => default;
    public struct Vector3
    {
        public float y;
        public Vector3 normalized => this;
        public float sqrMagnitude => y * y;
        public static Vector3 operator -(Vector3 a, Vector3 b) => new() { y = a.y - b.y };
        public static float Angle(Vector3 a, Vector3 b) => 35;
    }
    private enum EBotSprintStatus { Canceling, Pausing, CantSprint, NoStamina, Running, Turning, None }
    private Scene PlayerComponent => this;
    private Scene MovementContext => this;
    private Scene Physical => this;
    private Scene Stamina => this;
    private Scene CharacterController => this;
    private Vector3 CurrentControlLookDirection => default;
    private float NormalValue => 1;
    private bool WantToSprint => true;
    private bool IsSprintEnabled => true;
    private bool CanSprint => true;
    private bool CancelRequested => false;
    private bool PausedRequested => false;
    private int SprintUrgency => 1;
    private static class Util
    {
        public static bool ShallStartSprintStamina(float s, int u) => true;
        public static bool ShallPauseSprintStamina(float s, int u) => false;
    }
    internal sealed partial class AISoundData
    {
        public AISoundData Sound => this;
        public Enemy Enemy { get; } = new();
        public float PlayerDistance => 50;
        public SAINSoundType SoundType => SAINSoundType.Shot;
        public object HeardPlayerComponent => this;
        public float TimeCreated => 10;
        public float SoundTravelTime => .125f;
        public float ReactionDelay { get; set; }
        public bool Active { get; set; } = true;
        public bool IsValid() => Active;
    }
    private readonly List<AISoundData> SoundDataToReactTo = new();
    private int reactions;
    public record EnemyPlace(float DistanceToEnemyRealPosition = 75)
    {
        public float DistanceToBot => 15;
        public Vector3 Position => default;
    }
    private readonly Enemy current = new();
    private Scene EnemyController => this;
    private Enemy GetEnemy(string id, bool active) => current;
    private bool HasEnemy;
    private bool IsIgnoringSounds(bool includingGunfire) => false;
    private readonly List<(float Due, Enemy Source, object Report, float DistanceSqr, float Dispersion)> _pendingImpacts = [];
    private void ReportImpact(Enemy source, object report, float time, float distance, float dispersion) => reactions++;

    private const float MIN_DISTANCE_LAST_KNOWN_NO_RANDOMIZATION = 3, MAX_DISTANCE_LASTKNOWN_REDUCE_RANDOM = 50,
        MIN_COEF_LASTKNOWN_REDUCE_RANDOM = .05f;
    private float radius;
    private float GetBaseDispersion(float distance, SAINSoundType type) => .4f;
    private float GetDispersionModifier(Enemy enemy) => 1;
    private bool GetRandomReachablePointAroundPlayer(object player, float r, float y, out Vector3 result, float range, int tries)
    {
        radius = r;
        result = default;
        return true;
    }
    private static class Mathf
    {
        public static float Clamp(float x, float a, float b) => Math.Clamp(x, a, b);
        public static float InverseLerp(float a, float b, float v) => (v - a) / (b - a);
        public static float Lerp(float a, float b, float t) => a + (b - a) * t;
    }
    private void TryReactToSound(AISoundData _) => reactions++;
}
