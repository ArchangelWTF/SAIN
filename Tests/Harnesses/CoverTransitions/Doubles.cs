extern alias math;
global using Vector3=math::UnityEngine.Vector3;
using SAIN.Components;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.SubComponents.CoverFinder;
using UnityEngine;
using UnityEngine.AI;

namespace SAIN {
    internal static class Logger {
        internal static bool DebugEnabled => false;
        internal static bool InfoEnabled => false;
        internal static void LogInfo(string message) { }
        internal static void LogDebug(string message) { }
    }
}

namespace UnityEngine {
    internal static class Time {public static float time;public static int frameCount;}
    internal class Collider {}
    internal enum QueryTriggerInteraction {Ignore}
    internal static class Physics {
        internal static Func<Vector3,bool> Protected=_=>false;
        internal static Func<Vector3,Vector3,float,int,bool> Obstructed=(_,_,_,_)=>false;
        internal static bool Raycast(Vector3 from,Vector3 dir,float distance,int mask,QueryTriggerInteraction trigger)
            => Obstructed(from,dir,distance,mask);
        internal static bool Linecast(Vector3 end,Vector3 start,int mask,QueryTriggerInteraction trigger)=>Protected(end);
    }
}
namespace UnityEngine.AI {
    internal enum NavMeshPathStatus {PathComplete,PathPartial}
    internal abstract class PathData { public NavMeshPath NavMeshPath => (NavMeshPath)this; }
    internal class NavMeshPath : PathData {
        public NavMeshPathStatus status;
        public NavMeshPathStatus PathStatus=>status;
        public Vector3[] corners;
        public bool Moving,Crawling;
        public SAIN.Models.Enums.EBotMoveStatus Status => Moving ? SAIN.Models.Enums.EBotMoveStatus.Moving : SAIN.Models.Enums.EBotMoveStatus.Paused;
        public Vector3 Destination=>corners[^1];
    }
}
namespace EFT.Ballistics {
    internal class DamageInfo {public Shooter Player;public Vector3 Direction;}
    internal class Shooter {public Shooter iPlayer=>this;public string ProfileId;}
}
namespace SAIN.Layers.Combat.Solo.Cover {internal class SeekCoverAction {}}
namespace SAIN.Preset.Shared.Enums {internal enum CoverStatus {InCover,Far} internal enum ESelfActionType{None,Surgery,FirstAid} internal enum ECombatDecision {SeekCover,ShiftCover}}
namespace SAIN.Models.Enums {internal enum ESprintUrgency {High} internal enum EBotMoveStatus {Moving,Paused}}
namespace SAIN.SAINComponent.Classes.EnemyClasses {internal class Enemy {public Vector3? LastKnownPosition;public bool IsVisible;public float TimeSinceLastKnownUpdated;}}
namespace SAIN.SAINComponent.SubComponents.CoverFinder {
    internal partial class CoverPoint {
        public Collider Collider=new(); public Vector3 Position; public float CoverHeight;public bool IsBad;
        public CoverPoint CoverData=>this;
        private sealed class Hits {internal bool Spotted;internal float TimeSpotted;}
        private readonly Hits _hitsInCover=new();
        public bool Hit;
        public float GetDistance(Vector3 pos)=>(Position-pos).magnitude;
        public CoverStatus GetStraightDistanceStatus(float meters)=>meters<=.75f?CoverStatus.InCover:CoverStatus.Far;
        private bool checkSpotted()=>Hit;
        private void ResetGetHit(){Hit=false;_hitsInCover.Spotted=false;}
    }
    internal static partial class SeasonalCover { internal static bool FoliageCoverCollider(Collider c)=>false; internal static bool SeasonalCoverUsable(BotComponent bot,CoverPoint point)=>true;}
}
namespace SAIN.Components {
    internal class TestJournal { internal void Detail(BotComponent bot, string feature, string stage, object data) { } }
    internal class BotComponent {
        internal string ProfileId => "observer";
        internal TestJournal DiagnosticJournal => null;
        public SAIN.SAINComponent.Classes.SAINCoverClass Cover;
        public BotComponent(){Cover=new(this);}
        public object CurrentAction;public Enemy GoalEnemy=new();public ECombatDecision CurrentCombatDecision; public ESelfActionType CurrentSelfDecision;
        public bool BotActive=true,IsDead,GameEnding,Allowed=true,Supported=true;
        public BotComponent BotOwner=>this;public BotComponent Medical=>this;public BotComponent Memory=>this;
        public BotComponent Player=>this; public BotComponent DoorOpener=>this;
        public BotComponent Medecine=>this; public BotComponent FirstAid=>this; public BotComponent AfterContact=>this;
        public bool IsSprintEnabled,Interacting,Using;
        public Vector3 Velocity;
        public NavMeshPath RecoveryPath;
        public CoverPoint RecoveryCover;
        public CoverPoint TreatmentCover(NavMeshPath path)=>RecoveryPath==path?RecoveryCover:null;
        public float TimeSinceShot=10;public bool IsUnderFire;
        public Vector3 EyePosition=>Position+Vector3.up*1.6f;
        public IEnumerable<Enemy> KnownEnemies=>Enemies.Values;
        public BotComponent Transform=>this;public BotComponent EnemyController=>this;public BotComponent Decision=>this;
        public BotComponent Mover=>this;public Dictionary<string,Enemy> Enemies=new();
        public Vector3 Position, LookDirection=Vector3.forward;public NavMeshPath ActivePath;public int Starts,Reports;
        public int GetInstanceID()=>2;
        public bool CanGoToPoint(Vector3 to,out NavMeshPath path,bool complete,float radius){path=new(){corners=[Position,to]};return true;}
        public bool RunToPointByWay(NavMeshPath path,bool sprint,float reach,SAIN.Models.Enums.ESprintUrgency urgency,bool stop){
            Starts++;ActivePath=path;path.Moving=true;return true;
        }
        public void ReplayExecution(string feature,string stage)=>Reports++;
        public void OnTacticalManeuver(string feature,string stage){}
    }
}
namespace SAIN.SAINComponent.Classes {
    internal static class TacticalIntegration {internal static bool Allows(BotComponent b)=>b.Allowed;}
    internal static class TacticalRoleScope { internal static bool Supports(BotComponent b)=>b.Supported; internal static bool AllowsCustomRole(BotComponent b)=>true; internal static bool OwnsNativeCorrections(BotComponent b)=>Supports(b)&&b.Allowed; }
    internal static class LayersMaskController {public const int HighPolyWithTerrainMask=5, Foliage=4;}
    internal class SAINPlugin {public static SAINPlugin LoadedPreset=new();public SAINPlugin GlobalSettings=>this;public SAINPlugin General=>this;public bool LeaveSpottedCover=true;}
    public partial class SAINCoverClass {
        internal SAINCoverClass(BotComponent bot)=>Bot=bot;
        internal bool PreferWalk()=>KeepWalkingForFirstAid();
        internal readonly BotComponent Bot;internal CoverPoint CoverInUse,CoverPoint_MovingTo;
        internal List<CoverPoint> CoverPoints=new();
        internal void Hit(EFT.Ballistics.DamageInfo hit)=>ObserveEscapeHit(Bot,CoverInUse,hit);
        internal bool Tick()=>CurrentEscape(Bot) is {Repeated:true} e && TryEscapeExposedCover(Bot,e);
    }
}
