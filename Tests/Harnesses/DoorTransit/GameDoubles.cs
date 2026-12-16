namespace UnityEngine
{
    using Numerics = System.Numerics.Vector3;
    public struct Vector3(float x, float y, float z)
    {
        public float x = x, y = y, z = z;
        public static Vector3 up => new(0, 1, 0);
        public float magnitude => new Numerics(x, y, z).Length();
        public float sqrMagnitude => new Numerics(x, y, z).LengthSquared();
        public Vector3 normalized => magnitude > 0 ? this / magnitude : default;
        public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator /(Vector3 a, float b) => new(a.x/b,a.y/b,a.z/b);
        public static Vector3 operator *(Vector3 a, float b) => new(a.x*b,a.y*b,a.z*b);
        public static float Dot(Vector3 a, Vector3 b) => a.x*b.x+a.y*b.y+a.z*b.z;
    }
    public class Collider
    {
        public bool isTrigger, enabled = true;
        public GameObject gameObject = new();
        public Bounds bounds;
        public object ParentComponent;
        public T GetComponentInParent<T>() where T:class => ParentComponent as T;
        public T GetComponent<T>() where T:class => null;
        public bool Raycast(Ray ray, out RaycastHit hit, float distance)
        {
            hit = new RaycastHit {collider = this};
            return this == Physics.Hit;
        }
    }
    public class GameObject { public bool activeInHierarchy = true; }
    public struct Bounds { public Vector3 min; }
    public struct Ray { public Vector3 origin, direction; }
    public struct Color { public static Color red => default; }
    public struct RaycastHit { public Collider collider; public Vector3 point; }
    public static class Time
    {
        public static float time;
        public static int frameCount;
        public static double timeAsDouble => time;
    }
    public enum QueryTriggerInteraction { Ignore }
    public static class Mathf
    {
        public static float Abs(float value) => MathF.Abs(value);
        public static float DeltaAngle(float from, float to) => ((to - from) % 360 + 540) % 360 - 180;
    }
    public static class Physics
    {
        public static Collider Hit;
        public static int? RequiredMask;
        public static bool SphereCast(Ray ray,float radius,out RaycastHit hit,float distance,int mask) =>
            SphereCast(ray.origin,radius,ray.direction,out hit,distance,mask,QueryTriggerInteraction.Ignore);
        public static bool SphereCast(Vector3 from,float radius, Vector3 direction,out RaycastHit hit,float distance,int mask,QueryTriggerInteraction trigger)
        {
            hit = new RaycastHit {collider = Hit};
            return Hit != null && (!RequiredMask.HasValue || mask==RequiredMask.Value);
        }
    }
}
namespace UnityEngine.AI
{
    public struct NavMeshHit { public Vector3 position; }
    public static class NavMesh
    {
        public const int AllAreas = -1;
        public static bool HasRoom = true;
        public static bool SamplePosition(Vector3 at, out NavMeshHit hit, float range, int areas)
        {
            hit = new NavMeshHit { position = at };
            return HasRoom;
        }
    }
}
namespace Comfort.Common
{
    public static class Singleton<T> where T : class { public static T Instance; }
}
namespace EFT
{
    public class GameWorld { public List<SAIN.SAINComponent.Classes.Mover.PlayerDouble> AllAlivePlayersList = []; }
    public enum EBotMoverState { Idle, NearDoor }
    public enum EInteractionType { Open, Close, Breach }
    public enum EPlayerState { None, BreachDoor }
}
namespace EFT.Interactive
{
    public enum EDoorState { Locked, Shut, Open, Interacting, Breaching }
    public class Door
    {
        public string Id;
        public bool NoInteractionsAllowed;
        public bool enabled = true, Operatable = true;
        public UnityEngine.GameObject gameObject = new();
        public EDoorState DoorState;
        public float CurrentAngle;
        public float GetAngle(EDoorState state) => state == EDoorState.Open ? 90 : 0;
        public UnityEngine.Collider Collider = new();
        public List<UnityEngine.Collider> CollisionColliders = [];
        public static (bool Succeeded, object Value) Interact(object player,EFT.EInteractionType type) => (true,null);
        public (UnityEngine.Vector3 InteractionPosition, bool unused) GetBreakInParameters(UnityEngine.Vector3 pos) => (pos,false);
        public bool BreachSuccessRoll(UnityEngine.Vector3 pos) => false;
    }
}
namespace SAIN.Preset.Shared.GlobalSettings.Categories.General
{
    public class DoorSettings
    {
        public bool DoorTransitEnabled = true, StepClearOfDoors = true, CloseBlockingDoors;
        public float DoorTransitSpeedCap = .25f, DoorTransitAnticipation = 3f, DoorTransitSlowDistance = 1.5f, DoorTransitBlockedLimit = 4f;
    }
}
namespace SAIN.SAINComponent.Classes.Mover
{
    using UnityEngine;
    using EFT;
    using EFT.Interactive;
    using SAIN.Preset.Shared.GlobalSettings.Categories.General;
    public class NavMeshDoorLink
    {
        public string name = "DoorLink";
        public int Id;
        public Vector3 Close1,Close2_Normal,Open1,Open2;
        public Vector3 MidClose => (Close1 + Close2_Normal) / 2f;
        public Vector3 MidOpen => (Open1 + Open2) / 2f;
        public Door Door = new();
        public Owner Opening;
        public float BottomY;
        public bool CanUse = true;
        public bool ShallInteract() => CanUse;
        public NavMeshDoorLink transform => this;
        public Vector3 position => Open1;
    }
    public class NavGraphVoxelSimple { public List<NavMeshDoorLink> DoorLinks = []; }
    public class Config { public Config GlobalSettings => this; public Config General => this; public DoorSettings Doors = new(); }
    public static class SAINPlugin { public static Config LoadedPreset = new(); }
    public static class LayersMaskController { public static int PlayerStaticDoorMask,DoorLayer; }
    public class PlayerDouble
    {
        public int GetInstanceID() => 47;
        public Vector3 Position;
        public PlayerDouble MovementContext => this;
        public bool IsGrounded = true;
        public PlayerDouble CurrentState => this;
        public EPlayerState Name;
        public void ResetCanUsePropState() { }
        public void StartInteraction(Door door,object value,object callback) { }
        public void ExecuteInteraction(Door door,object value) { }
    }
    public class Owner
    {
        public Owner VoxelesPersonalData => this;
        public Owner DoorOpener => this;
        public Owner Mover => this;
        public EFT.EBotMoverState CurrentState;
        public int Updates;
        public void UpdateDoorInteractionStatus() { Updates++; Interacting = false; }
        public NavGraphVoxelSimple CurVoxel = new();
        public bool Interacting;
        public Owner AIData => this;
        public Owner Memory => this;
        public bool IsUnderFire;
        public void SetPosToVoxel(Vector3 pos) { }
    }
    public class Actor
    {
        public DoorOpener DoorOpener;
        public string ProfileId = "subject";
        public bool SAINLayersActive = true, Eligible = true, HasAuthority = true;
        public Actor Mover => this;
        public IBotPathData ActivePath;
        public object CurrentAction = new();
        public TacticDouble DoorTactic = new();
        public Vector3 Position;
        public PlayerDouble Player = new();
        public Vector3 NavMeshPosition => Position;
        public Actor GoalEnemy => null;
        public Actor Info => this;
        public Actor PersonalitySettings => this;
        public Actor General => this;
        public bool KickOpenAllDoors, InLineOfSight;
        public float? TimeSinceSeen;
    }
    public class TacticDouble { public bool Active; }
    public static class DoorSwingSpace
    {
        public static Door Touching;
        internal static List<UnityEngine.Collider> LivePanels(Door door) => door.CollisionColliders.FindAll(p => p != null && p.enabled && !p.isTrigger && p.gameObject.activeInHierarchy);
        internal static bool TryGetSwing(Door door, out DoorSwing swing) =>
            DoorSwing.TryCreate(new(-.5f,0,0), new(1,0,0), new(0,0,-1), out swing);
        internal static Door NearestPhysicalLeaf(Vector3 start, Vector3 end, float radius, Func<Door,bool> eligible, out float distance)
        {
            distance = 0;
            return Touching != null && eligible(Touching) ? Touching : null;
        }
    }
    public struct CornerMoveData { public Vector3 CornerDirectionFromBotNormal; }
    public interface IBotPathData { CornerMoveData CurrentCornerMoveData {get;} }
    public partial class BotPathDataManual : IBotPathData
    {
        public Actor Bot;
        public bool CancelRequested, PausedRequested, Moving = true;
        public int CurrentIndex;
        public float TimeStarted = 1;
        public List<Corner> PathCorners = [];
        public Corner GetCurrentCorner() => PathCorners[CurrentIndex];
        public CornerMoveData CurrentCornerMoveData => new() {CornerDirectionFromBotNormal = (GetCurrentCorner().Position - Bot.Position).normalized};
    }
    public record Corner(Vector3 Position);
    public static class TacticalRoleScope { public static bool Supports(Actor b) => b.Eligible; }
    public static class TacticalIntegration { public static bool Allows(Actor b) => b.HasAuthority; }
    public static class Logger { public static void LogWarning(string message) { } public static void LogDebug(string message) { } }
    public partial class DoorOpener
    {
        private bool TrySelectTacticalEntry(DoorDataStruct data, EFT.EInteractionType type, IBotPathData path) => false;
        public DoorOpener() : this(new SAIN.Components.BotComponent()) { }
        public List<DoorDataStruct> Candidates => _interactionDoors;
        public bool ProtectEntryPath, HasTacticalEntry;
        private static bool Movable(Door door) => true;
        private static bool CanClosePhysicalLeaf(Door door, NavMeshDoorLink link) => door.DoorState == EDoorState.Open;
        private static bool DoorBusy(Door door, int linkId, bool ignoreOwnAnimation) => false;
        public bool Animating;
        private bool InNativeDoorAnimation() => Animating;
        public void SetOwnInteraction(bool value) => Interacting = value;
        public bool SelectionSuppressed(IBotPathData path) => SuppressDoorSelection(path);
        public void Succeeded(DoorDataStruct data) => RememberTransitInteraction(data, Time.time);
        public bool Select(bool native, ref EInteractionType type, ref DoorDataStruct data, ref int index) =>
            SelectTransitDoor(native, ref type, ref data, ref index, Time.time);
    }
}
namespace SAIN.Components
{
    using SAIN.SAINComponent.Classes.Mover;
    public enum ESAINTickState { OnlyNoSleep }
    public class BotComponent : Actor { }
    public class BotComponentClassBase(BotComponent bot)
    {
        public BotComponent Bot = bot;
        public Owner BotOwner = new();
        public PlayerDouble Player => Bot.Player;
        public ESAINTickState TickRequirement;
    }
}
namespace SAIN.Helpers
{
    public static class DebugGizmos { public static void DrawLine(UnityEngine.Vector3 from,UnityEngine.Vector3 to,UnityEngine.Color color,float seconds,float distance,bool debug) { } }
}
namespace SAIN.Models.Enums { public enum ESprintUrgency { None, High } }
