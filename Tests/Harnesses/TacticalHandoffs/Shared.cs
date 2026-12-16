namespace Handoffs;
internal record struct Vector3(float x, float y, float z)
{
    public static Vector3 up => new(0,1,0);
    public static Vector3 zero => default;
    public float sqrMagnitude => x*x + y*y + z*z;
    public float magnitude => MathF.Sqrt(sqrMagnitude);
    public Vector3 normalized => magnitude>0 ? this/magnitude : zero;
    public static Vector3 operator +(Vector3 a,Vector3 b) => new(a.x+b.x,a.y+b.y,a.z+b.z);
    public static Vector3 operator -(Vector3 a,Vector3 b) => new(a.x-b.x,a.y-b.y,a.z-b.z);
    public static Vector3 operator *(Vector3 a,float d) => new(a.x*d,a.y*d,a.z*d);
    public static Vector3 operator /(Vector3 a,float d) => a*(1/d);
    public static Vector3 Cross(Vector3 a,Vector3 b) => new(a.y*b.z-a.z*b.y,a.z*b.x-a.x*b.z,a.x*b.y-a.y*b.x);
    public static float Distance(Vector3 a,Vector3 b) => (a-b).magnitude;
}
internal static class Mathf
{
    internal const float Rad2Deg=180/MathF.PI, Deg2Rad=MathF.PI/180;
    internal static float Atan2(float a,float b)=>MathF.Atan2(a,b);
    internal static float Sin(float a)=>MathF.Sin(a);
    internal static float Cos(float a)=>MathF.Cos(a);
    internal static float Clamp(float x,float low,float high)=>Math.Clamp(x,low,high);
    internal static float Max(float x,float y)=>Math.Max(x,y);
    internal static float Min(float x,float y)=>Math.Min(x,y);
    internal static float Abs(float x)=>Math.Abs(x);
}
internal static class Time { internal static float time; }
internal static class Random { internal static float value=.1f; internal static float Range(float a,float b)=>a; }
internal enum ESprintUrgency {High}
internal enum ETagStatus {Healthy,BadlyInjured,Dying}
internal enum ESelfActionType {None,Reload}
internal enum ECombatDecision {None,Combat,Retreat,SeekCover,ShiftCover}
internal enum ESquadDecision {None,Support}
internal enum EMode {Crossfire,ManeuverFlank}
internal enum EnvironmentType {Outdoor,Indoor}
internal enum NavMeshPathStatus {PathComplete,Partial}
internal class NavMeshPath {internal NavMeshPathStatus status; internal Vector3[] corners=[];}
internal record struct NavMeshHit(Vector3 position);
internal static class NavMesh {
    public const int AllAreas=-1;
    public static float FloorOffset;
    public static bool SamplePosition(Vector3 point,out NavMeshHit hit,float radius,int mask)
    {hit=new(point+Vector3.up*FloorOffset); return Mathf.Abs(FloorOffset)<=radius;}
}
internal class ActivePath {
    public int Renewals;
    public void RequestStartSprint(ESprintUrgency urgency,string reason) => Renewals++;
}
internal class Mover {
    public readonly List<string> Orders=[];
    public readonly Dictionary<NavMeshPath,ActivePath> Paths=[];
    public bool CanReach=true, Accept=true;
    public Vector3 LastTarget;
    public NavMeshPath LastPath;
    public bool CanGoToPoint(Vector3 target,out NavMeshPath path,bool complete=true)
    {LastTarget=target; path=new();return CanReach;}
    public bool RunToPointByWay(NavMeshPath p,bool complete,float radius,ESprintUrgency urgency,bool same) => Order(p,"run");
    public bool WalkToPointByWay(NavMeshPath p,bool complete=true,float radius=0,bool same=true) => Order(p,"walk");
    private bool Order(NavMeshPath p,string kind) {Orders.Add(kind); if(Accept) Paths[LastPath=p]=new();return Accept;}
    public ActivePath FindTacticalRoute(NavMeshPath p)=>Paths.GetValueOrDefault(p);
    public void CancelTacticalRoute(NavMeshPath p) {Paths.Remove(p);Orders.Add("cancel");}
}
internal class Enemy {
    public string EnemyProfileId="one";
    public bool IsVisible, IsZombie, EnemyKnown=true;
    public float TimeSinceLastKnownUpdated;
    public Vector3 EnemyPosition; public Vector3? LastKnownPosition;
    public Player EnemyPlayer=new();
    public Knowledge KnownPlaces=new();public bool InLineOfSight; public Hearing Hearing=new();
}
internal class Knowledge {public Vector3? LastKnownPosition;}
internal class Player {public EnvironmentType Environment; public Hands HandsController=new FirearmController();
    internal class FirearmController : Hands {
        internal bool Blindfire, Active;
        internal bool CanStartReload()=>!Active;
        internal bool IsInReloadOperation()=>Active;
        internal bool IsHandsProcessing()=>false;
    }}
internal class Weapon {}
internal static class ReloadMagazineGain {internal static bool HasRoomForLooseAmmo(object weapon)=>true;}
internal class Hands {public object Item=new Weapon();}
internal class MedHands : Hands, IMedsController {}
internal interface IMedsController {}
internal class Health {public ETagStatus HealthStatus; public bool BadlyInjured,Dying;}
internal class Memory {public bool IsUnderFire; public Health Health=new();}
internal class FirstAidState {public bool Using;}
internal class Treatment {public bool Using,ProtectPosture; public FirstAidState FirstAid=new();}
internal class Reload {
    public bool Reloading; public int MagazineRequests;
    public bool CanReload(bool force,out object magazine,out List<object> rounds){magazine=new();rounds=null;return true;}
    public void ReloadMagazine(object item)=>MagazineRequests++;
    public void ReloadAmmo(List<object> rounds)=>MagazineRequests++;
}
internal class SwitchState {public bool IsChanging,ThrowindNow;}
internal readonly struct RifleReloadCheck : IDisposable
{
    public RifleReloadCheck(BotComponent bot) { }
    public void Dispose() { }
}
internal class WeaponManager {public Reload Reload=new();public SwitchState Selector=new(),Grenades=new();}
internal class ShootData {public void EndShoot(){}}
internal class Door {public bool Interacting,Active;}
internal class Grenades {public object GrenadeDangerPoint;}
internal class Owner {public Group BotsGroup=new();public Treatment Medecine=new(); public Memory Memory=new();public Door DoorOpener=new();public ShootData ShootData=new();public WeaponManager WeaponManager=new();}
internal class Info {public string Personality="Normal";}
internal class Decisions {public Handoff EnemyDecisions = new(); internal class Handoff { public bool HandedBack; } public ECombatDecision CurrentCombatDecision; public ESelfActionType CurrentSelfDecision; public ESquadDecision CurrentSquadDecision;}
internal enum CoverStatus { Far, InCover }
internal static class SeasonalCover { public static bool FoliageCoverCollider(object collider)=>false; }
internal class CoverPoint {
    public object Collider = new(); public bool Spotted;
    public float GetDistance(Vector3 pos)=>Vector3.Distance(Position,pos);
    public CoverStatus GetStraightDistanceStatus(float distance)=>distance<=.75f ? CoverStatus.InCover : CoverStatus.Far;
    public bool BotInThisCover; public Vector3 Position; public Data CoverData=new();}
internal class Data {public bool IsBad;}
internal class Cover {public CoverPoint CoverInUse,CoverPoint_MovingTo;public bool Walking; public bool WalkingToMedicalCover()=>Walking;}
internal class Squad {public BotComponent LeaderComponent; public Dictionary<string,BotComponent> Members=[];}
internal class SelfActions {
    public Vector3? CheckedThreat; public bool CanTreat;
    public bool TryStartFirstAid(Vector3? threat){CheckedThreat=threat;return CanTreat;}
}
internal class BotComponent {
    internal DiagnosticJournalStub DiagnosticJournal => null;
    public string ProfileId="bot";public bool IsDead,BotActive=true,SAINLayersActive=true,Local=true,Supported=true;
    public Vector3 Position;
    public Treatment Medical=new();public Memory Memory=new();public Owner BotOwner=new();public Mover Mover=new();public Player Player=new();
    public Info Info=new();public Decisions Decision=new();public Squad Squad=new();public SelfActions SelfActions=new();public Cover Cover=new();
    public EnemyList EnemyController=new();public Enemy GoalEnemy;public Door DoorTactic=new();public Grenades Grenade=new();
    public readonly List<string> Events=[];
    public void OnTacticalManeuver(string _feature,string _phase)=>Events.Add(_phase);
}
internal static class TacticalRoleScope {public static bool Supports(BotComponent bot)=>bot.Supported;}
internal static class TacticalIntegration {public static bool Allows(BotComponent bot)=>bot.Local;}
internal class Config {
    public bool Enabled=true,SearchRoomClear=true,RoomClear=true,Crossfire=true;
    public float ApproachContactLifetime=60,SearchRoomClearMaxInfoAge=120,ResumeWindow=45;
    public float ExplosionContactRange=40; public bool HearNearbyThrower=true;
    public float CrossfireMinAngle=35,CrossfireIndoorMinAngle=25,CrossfireBackDoorHoldTime=20;
    public bool ResumeAfterThirdParty=true, CrossfireBackDoor=true,CrossfireBackDoorPush=true,CoverBusySquadmate,RecoverAfterContact=true;
    public Dictionary<string,double> EntryChance=new(){{"Normal",100}};
}
internal class SettingsBag {public Config General=new();}
internal class Preset {public SettingsBag GlobalSettings=new();}
internal static class SAINPlugin {public static Preset LoadedPreset=new();}
internal static class Verify {public static int Count;public static void That(bool value,string label){if(!value)throw new Exception(label);Count++;}}
