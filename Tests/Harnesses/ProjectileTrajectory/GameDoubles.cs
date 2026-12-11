namespace UnityEngine
{
    public struct Vector3(float x, float y, float z)
    {
        public float x=x, y=y, z=z;
        public static Vector3 up=>new(0,1,0);
        public float sqrMagnitude=>x*x+y*y+z*z;
        public Vector3 normalized=>this*(1f/MathF.Sqrt(sqrMagnitude));
        public static float Distance(Vector3 a,Vector3 b)=>MathF.Sqrt((a-b).sqrMagnitude);
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator *(Vector3 a,float b)=>new(a.x*b,a.y*b,a.z*b);
    }
    public static class Time { public static float time; public static int frameCount; }
    public static class Random { public static float value; public static int Range(int a,int b)=>a; public static float Range(float a,float b)=>a; }
    public static class Mathf { public static float Sqrt(float n)=>MathF.Sqrt(n); public static float Max(float a,float b)=>Math.Max(a,b); public static float Abs(float f)=>Math.Abs(f); public static float Clamp(float f,float min,float max)=>Math.Clamp(f,min,max); }
    public static class Physics { public static bool Linecast(Vector3 a,Vector3 b,int mask)=>false; }
}
public class LayersMaskController { public static int HighPolyWithTerrainMask=1; }
public enum AIGreandeAng { ang5=5,ang15=15,ang25=25,ang35=35,ang45=45 }
public class AIGreanageThrowData
{
    public bool CanThrow;
    public bool ThrowComplete;
    public object GrenadeType;
    public UnityEngine.Vector3 Target, Position, Direction;
    public float Force,Ang,CreatedTime;
}
public static class AIGrenadeHelper
{
    public static Func<UnityEngine.Vector3,bool> Accept = _=>true;
    public static List<AIGreanageThrowData> Calls=[];
    public static AIGreanageThrowData CanThrowGrenade2(UnityEngine.Vector3 origin,UnityEngine.Vector3 target,float power,AIGreandeAng angle,float p,float q)
    {
        var result=new AIGreanageThrowData { CanThrow=Accept(target),Target=target,Position=origin,Force=1,Ang=(int)angle,CreatedTime=UnityEngine.Time.time };
        Calls.Add(result); return result;
    }
}
public enum ETagStatus { Normal,BadlyInjured,Dying }
public enum EnvironmentType { Outdoor,Indoor }
public static class Logger { public static void LogError(Exception e) {} }
namespace EFT.Interactive { public enum EDoorState {Open,Shut} public class Door {public EDoorState DoorState;} }
namespace EFT.InventoryLogic
{
    public enum ThrowWeapType {frag_grenade,flash_grenade,smoke_grenade}
    public enum EPlayerItems {Equipment}
    public class ThrowWeap
    {
        public string Id = Guid.NewGuid().ToString();
        public ThrowWeapType ThrowType;
        public bool IsDummy;
        public float MaxExplosionDistance=2, EmitTime, MinTimeToContactExplode=-1, GetExplDelay=3;
        public UnityEngine.Vector3 Blindness, Contusion;
        public int FragmentsCount;
    }
}
namespace EFT
{
    public class FakePlayer { public EnvironmentType Environment; public Inventory Inventory = new(); }
    public class Inventory { public List<object> Slots=[]; public IEnumerable<object> GetPlayerItems(InventoryLogic.EPlayerItems type)=>Slots; }
    public class Grenade { public object WeaponSource; }
    public class BotGrenadeController
    {
        public bool ThrowindNow;
        public float MaxPower=10;
        public InventoryLogic.ThrowWeap grenade;
        public AIGreanageThrowData AIGreanageThrowData;
        public void SetThrowParams(InventoryLogic.ThrowWeap item)=>grenade=item;
    }
}
namespace SAIN.SAINComponent.Classes.EnemyClasses
{
    public class EnemyPlace {public UnityEngine.Vector3 Position=new(20,0,0);public float DistanceToBot=>MathF.Sqrt(Position.sqrMagnitude);}
    public class Places {public EnemyPlace LastKnownPlace,LastSeenPlace,LastHeardPlace;}
    public class Enemy {public string EnemyProfileId="subject"; public Places KnownPlaces=new(); public float TimeSinceLastKnownUpdated; public EnemyPath Path=new(); public UnityEngine.Vector3? VisiblePathPoint; public bool IsVisible; public EFT.FakePlayer EnemyPlayer=new(); public OpponentStatus Status=new();}
    public class OpponentStatus {public int VulnerableAction;}
    public class EnemyPath {public float PathLength=20;}
}
namespace SAIN.SAINComponent.Classes.WeaponFunction
{
    using SAIN.SAINComponent.Classes.EnemyClasses;
    using UnityEngine;
    internal static class TacticalRoleScope { public static bool Supports(GrenadeThrowDecider.TestBot bot) => true; }
    internal static class TacticalIntegration { public static bool Allows(GrenadeThrowDecider.TestBot bot) => bot.LocalOwner; }
    public partial class GrenadeThrowDecider
    {
        public class WeaponGrenades
        {
            public EFT.InventoryLogic.ThrowWeap grenade=new(); public bool ReadyToThrow=true;
            public AIGreanageThrowData AIGreanageThrowData; public int SquadNotifications; public bool SetThrowData(AIGreanageThrowData d){SquadNotifications++;AIGreanageThrowData=d;return d.CanThrow;}
        }
        public class Settings {public float TacticalThrowRange=45,TacticalThrowCornerDistance=5,DoorThrowDepthFirst=1.8f,DoorThrowDepthSecond=1.2f,DoorThrowDepthThird=2.6f,PreparedThrowLifetime=.5f; public bool JudgeOffensiveGrenades=true; public bool GrenadeCornerTargets=true,GrenadeDoorTargets=true;
            public bool FilterOffensiveGrenades=true,AllowOffensiveFlash=true,ChooseTimedGrenade=true,PreferShortGrenadeIndoors=true;
            public Difficulty TacticalDifficulty=new();
            public float GrenadeJudgmentChance=50,ShortGrenadeDistance=20,MinimumGrenadeTimer=2.5f;}
        public class Difficulty { public float ThrowRetryMin=3, ThrowRetryMax=6, CampBonus=30, RoomBonus=10, VulnerableBonus=15; }
        public static class GlobalSettings {public static Settings General=new();}
        public class Transform {public Transform WeaponData=>this;public Vector3 WeaponRoot;}
        public class Owner {public Owner Memory=>this; public Owner WeaponManager=>this;public bool IsUnderFire; public WeaponGrenades Grenades=new();}
        public class DoorPlan {public EFT.Interactive.Door Result;public bool TryGetProjectileDoor(Vector3 known,out EFT.Interactive.Door door,out Vector3 center,out Vector3 intoRoom){door=Result;center=new(10,0,0);intoRoom=new(1,0,0);return Result!=null;}}
        public class Journal
        {
            public bool Sample(string actor, string feature) => false;
            public void Detail(TestBot bot, string feature, string stage, object data, string target = null) { }
        }
        public class TestBot
        {
            public string ProfileId => "bot";
            public Journal DiagnosticJournal => null;
            public TestBot Memory=>this;public TestBot Health=>this;public TestBot EnemyController=>this;public TestBot Location=>this;
            public ETagStatus HealthStatus; public List<Enemy> VisibleEnemies=[];public Enemy GoalEnemy=new();public Vector3 Position;
            public Transform Transform=new();public bool IsIndoors,LocalOwner=true;public void ObserveTacticalEnvironment(bool ceiling){}
            public DoorPlan DoorTactic=new();
            public void OnTacticalManeuver(string code,string stage){}
        }
        public TestBot Bot=new();public Owner BotOwner=new();public EFT.FakePlayer Player=new();
        private readonly AIGreanageThrowData[] _validThrowsBuffer=new AIGreanageThrowData[6];
        private static readonly AIGreandeAng[] _outdoorAngles=[AIGreandeAng.ang15,AIGreandeAng.ang25,AIGreandeAng.ang35,AIGreandeAng.ang45];
        public bool FriendlyClear=true; public int Throws;private float _maxPower=1,_nextPossibleAttempt;
        private bool CheckFriendlyDistances(Vector3 target)=>FriendlyClear;private float GetThrowBestRange()=>1;
        private Vector3 Randomize(Vector3 pos,Vector3 dir,float dispersion)=>pos;private float GetThrowDispersion(float distance)=>0;
        private float GetHeightJitter(float distance)=>0;internal bool AllowRelease = true; private bool TryThrowGrenade(){ if (!AllowRelease) return false; Throws++;return true;}
        public bool Tick(){Time.time+=.05f;Time.frameCount++;return TryTacticalThrow(Bot.GoalEnemy);}
        private readonly AIGreandeAng[] _indoorAngles=[AIGreandeAng.ang5,AIGreandeAng.ang15];
        private float _blindCornerDistToLastKnown_Max_SQR=25;
        public bool TestNativeTarget()=>FindThrowTarget(Bot.GoalEnemy);
        private bool TryThrowToPos(Vector3 pos,string label,float distance,params AIGreandeAng[] angles)
            => AIGrenadeHelper.CanThrowGrenade2(Bot.Position,pos,1,angles[0],0,0).CanThrow;
        public bool TestJudgment()=>WorthThrowing();
        public bool TestInventory(EFT.BotGrenadeController controller)=>PrepareCarriedGrenade(controller);
        public bool TestSelection(EFT.BotGrenadeController controller,AIGreanageThrowData arc)=>ApplyTimedGrenade(controller,arc);
    }
}
