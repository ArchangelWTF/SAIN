using SAIN.SAINComponent.Classes.Tactics.Contact;
namespace SAIN.SAINComponent.Classes.Tactics.Contact
{
    class ConflictAvoidanceConfig { public double RatWithdrawal,CowardWithdrawal,AggressiveWithdrawal,NormalWithdrawal,
        WithdrawalCargoBonus,WithdrawalExtractBonus,ChanceScale=1; }
}
record struct Vector3(float X,float Y=0)
{
    public float magnitude => MathF.Sqrt(sqrMagnitude);
    public float sqrMagnitude=>X*X+Y*Y; public Vector3 normalized=>this*(1/MathF.Sqrt(sqrMagnitude));
    public static Vector3 up=>new(0,1); public static Vector3 operator-(Vector3 a,Vector3 b)=>new(a.X-b.X,a.Y-b.Y);
    public static Vector3 operator+(Vector3 a,Vector3 b)=>new(a.X+b.X,a.Y+b.Y);
    public static Vector3 operator*(Vector3 a,float b)=>new(a.X*b,a.Y*b);
    public static float Dot(Vector3 a,Vector3 b)=>a.X*b.X+a.Y*b.Y;
    public static Vector3 ProjectOnPlane(Vector3 a,Vector3 b)=>new(a.X);
}
static class Physics { public static bool Wall;public static bool Linecast(Vector3 a,Vector3 b,int c)=>Wall; }
static class LayersMaskController { public const int HighPolyWithTerrainMask=1; }
class Time { public static float time; }
interface IPlayer { string ProfileId{get;} }
class Player(string id):IPlayer
{
    public string ProfileId=>id; public bool IsAI=true, IsAlive; public Player HealthController=>this;
    public Vector3 Position=new(4),LookDirection=new(1);
}
class Enemy(string id) { public string EnemyProfileId=id;public bool IsVisible,EnemyKnown=true;
    public float TimeSinceLastKnownUpdated;public Vector3? LastKnownPosition=new(5); }
enum ESelfActionType { None,Medical } enum ESquadDecision { None,Other } enum ECombatDecision { None,Freeze,MoveToEngage }
class Settings { public bool ReactToSquadLoss=true,AvoidConflicts=true; public Settings General=>this;public Settings TacticalEnvironment=>this; }
static class TacticalRoleScope { public static bool Supports(Actor b)=>true; }
static class TacticalIntegration { public static bool Allows(Actor b)=>true; public static bool CanRecordDeath(Player p)=>true; }
partial class Squad { public Dictionary<string,Actor> Members=new(); }
class Actor(string id,Squad team)
{
    internal DiagnosticJournalStub DiagnosticJournal => null;
    public Player Player=new(id); public bool IsDead=>!Player.IsAlive; public Squad Squad=team;
    public Vector3 EyePosition,Position; public bool CanRushEnemyReloadHeal=true,Reloading,Using;
    public ESelfActionType CurrentSelfDecision; public ESquadDecision CurrentSquadDecision;
    public Enemy GoalEnemy=new("killer");public Dictionary<string,Enemy> Enemies=new();
    public Actor Transform=>this;public Actor EnemyController=>this;public Actor Info=>this;
    public Actor PersonalitySettings=>this;public Actor Rush=>this;public Actor Decision=>this;
    public Actor WeaponManager=>this;public Actor Reload=>this;public Actor Medecine=>this;public Actor Mover=>this;
    public Actor SquadCombat=>this;public Decisions EnemyDecisions; public int Observations;
    public void OnTacticalManeuver(string feature,string detail)=>Observations++;
    public bool CanGoToPoint(Vector3 p,out Route r,bool partial){r=new(){corners=[Position,p]};return true;}
    public bool FindLossWatchPosition(Enemy e,Vector3 p,out Vector3 dest){dest=Position;return true;}
}
class Route { public Vector3[] corners; }
partial class Decisions(Actor actor)
{
    Actor Bot=>actor; Actor BotOwner=>actor; Settings GlobalSettings=new(); public bool Danger;
    public FightWithdrawal _withdrawal=new();bool ImmediateDanger(Enemy e)=>Danger;
    public ECombatDecision React(Enemy e)=>TryReactToLoss(e,out var value)?value:ECombatDecision.None;
}
