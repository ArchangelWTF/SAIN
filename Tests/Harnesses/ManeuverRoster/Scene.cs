record struct Vector3(float X, float Y=0, float Z=0)
{
    public float sqrMagnitude => X*X+Y*Y+Z*Z;
    public float magnitude=> MathF.Sqrt(sqrMagnitude);
    public Vector3 normalized=>this*(1/magnitude);
    public static Vector3 up=>new(0,1);
    public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    public static Vector3 operator -(Vector3 a)=>new(-a.X,-a.Y,-a.Z);
    public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
    public static Vector3 operator *(Vector3 a,float b)=>new(a.X*b,a.Y*b,a.Z*b);
}
enum EMode { ManeuverRear, ManeuverFire, ManeuverFlank }
enum ESelfActionType { None, Heal }
enum EPersonality { Normal, GigaChad, Chad, Wreckless, Rat }
enum ETagStatus { Healthy, BadlyInjured, Dying }
class Enemy
{
    public string EnemyProfileId="target"; public float TimeSinceLastKnownUpdated; public bool IsVisible;
    public Enemy KnownPlaces=>this; public Vector3? LastKnownPosition=new(25);
}
enum ESuppressionState { None, Heavy, Extreme }
class GameWorldComponent
{
    public static GameWorldComponent Instance = new();
    public GameWorldComponent TacticalJournal=>this;
    public bool WritesActions;
    public List<(string Bot,string Stage,string Detail)> Logs=new();
    public void Record(BotComponent bot,string kind,string stage,string detail,float value,string target)=>Logs.Add((bot.ProfileId,stage,detail));
}
class Squad
{
    public Dictionary<string,BotComponent> Members=new(); public Squad SquadInfo=>this;
    public Squad ObservedAssault=>this; public bool Assault;
    public bool HasRole(BotComponent b, Enemy e)=>Assault;
}
class BotComponent(string id,Squad squad)
{
    public string ProfileId=id; public Squad Squad=squad; public object BotsGroup=squad;
    public bool IsDead, IsUnderFire, Active, BotActive=true; public ESelfActionType CurrentSelfDecision;
    public EPersonality Personality; public ETagStatus HealthStatus; public float Ammo=1;
    public BotComponent BotOwner=>this; public BotComponent Memory=>this; public BotComponent Health=>this;
    public BotComponent Info=>this; public BotComponent Decision=>this; public BotComponent Transform=>this;
    public BotComponent SelfActionDecisions=>this; public bool WantsFirstAid;
    public BotComponent Suppression=>this; public ESuppressionState CurrentState; public string CurrentCombatDecision="Search";
    public BotComponent DoorTactic=>this; public Vector3 Position, LookDirection=new(1);
    public Enemy GoalEnemy=new(); public Actions SquadCombat;
}
static class TacticalRoleScope { public static bool Supports(BotComponent bot)=>true; }
static class TacticalIntegration { public static bool Allows(BotComponent bot)=>true; }
namespace SAIN.SAINComponent.Classes.WeaponFunction
{
    static class SAINBotSuppressClass { public static float CalcAmmoRatio(BotComponent bot,out int count){ count=30; return bot.Ammo; } }
}
static class Time { public static float time; }
static class Random { public static int Draws; public static float Roll; public static float value { get {Draws++;return Roll;} } }
class Session { public EMode Mode; public string EnemyId; public float ArriveTime; public bool Arrived; }
partial class Actions(BotComponent bot,string id)
{
    BotComponent Bot=>bot; BotComponent BotOwner=>bot;
    string SquadKey=>id;
    const float MANEUVER_TIME=25, MANEUVER_CONVERGE=5, MANEUVER_SQUAD_RADIUS=35;
    class Config { public float ManeuverChance=50, ManeuverRetry=25, MaxEnemyDistance=80; }
    static Config Settings=new(); readonly List<BotComponent> _maneuverMembers=new();
    static Dictionary<string,ManeuverPlan> _plans=new(); static Dictionary<string,float> _planCooldown=new();
    static Dictionary<string,(bool ok,float until)> _planRoll=new();
    public bool Active=>false; public float _cooldownUntil;
    Session _session; public EMode? Role=>_session?.Mode; public string LastEnd;
    static Vector3 Flat(Vector3 v)=>new(v.X,0,v.Z);
    void Start(EMode mode,Enemy e,Vector3 point,Vector3 look,BotComponent mate){_session=new(){Mode=mode,EnemyId=e.EnemyProfileId};}
    bool StartFlank(ManeuverPlan p,Enemy e,Vector3 known,out string why)
    { Start(EMode.ManeuverFlank,e,known,known,null); p.FlankerStarted=true; why="flank";return true; }
    void End(string why){LastEnd=why;_session=null;}
    public bool Decide(out string reason)=>TryManeuver(bot.GoalEnemy,bot.GoalEnemy.LastKnownPosition.Value,out reason);
    public bool Tick()=>TickManeuver(_session,Time.time);
    public void Spot()=>OnFlankerEnded("enemySpotted");
    public void Finish()=>FinishPlan(_plans[id]);
}
