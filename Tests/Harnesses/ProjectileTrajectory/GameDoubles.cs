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
    public static class Random { public static float value=>0; public static int Range(int a,int b)=>a; }
    public static class Physics { public static bool Linecast(Vector3 a,Vector3 b,int mask)=>false; }
}
public class LayersMaskController { public static int HighPolyWithTerrainMask=1; }
public enum AIGreandeAng { ang5=5,ang15=15,ang25=25,ang35=35,ang45=45 }
public class AIGreanageThrowData
{
    public bool CanThrow;
    public UnityEngine.Vector3 Target, Position;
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
namespace EFT.InventoryLogic { public class ThrowWeap {} }
namespace EFT { public class FakePlayer {public EnvironmentType Environment;} }
namespace SAIN.SAINComponent.Classes.EnemyClasses
{
    public class EnemyPlace {public UnityEngine.Vector3 Position=new(20,0,0);public float DistanceToBot=>MathF.Sqrt(Position.sqrMagnitude);}
    public class Places {public EnemyPlace LastKnownPlace,LastSeenPlace,LastHeardPlace;}
    public class Enemy {public string EnemyProfileId="subject"; public Places KnownPlaces=new(); public float TimeSinceLastKnownUpdated; public EnemyPath Path=new(); public UnityEngine.Vector3? VisiblePathPoint;}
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
            public AIGreanageThrowData AIGreanageThrowData; public bool SetThrowData(AIGreanageThrowData d){AIGreanageThrowData=d;return d.CanThrow;}
        }
        public class Settings {public float TacticalThrowRange=45,TacticalThrowCornerDistance=5,DoorThrowDepthFirst=1.8f,DoorThrowDepthSecond=1.2f,DoorThrowDepthThird=2.6f,PreparedThrowLifetime=.5f; public bool GrenadeCornerTargets=true,GrenadeDoorTargets=true;}
        public static class GlobalSettings {public static Settings General=new();}
        public class Transform {public Transform WeaponData=>this;public Vector3 WeaponRoot;}
        public class Owner {public Owner Memory=>this; public Owner WeaponManager=>this;public bool IsUnderFire; public WeaponGrenades Grenades=new();}
        public class DoorPlan {public EFT.Interactive.Door Result;public bool TryGetProjectileDoor(Vector3 known,out EFT.Interactive.Door door,out Vector3 center,out Vector3 intoRoom){door=Result;center=new(10,0,0);intoRoom=new(1,0,0);return Result!=null;}}
        public class TestBot
        {
            public TestBot Memory=>this;public TestBot Health=>this;public TestBot EnemyController=>this;public TestBot Location=>this;
            public ETagStatus HealthStatus; public List<Enemy> VisibleEnemies=[];public Enemy GoalEnemy=new();public Vector3 Position;
            public Transform Transform=new();public bool IsIndoors,LocalOwner=true;public void ObserveTacticalEnvironment(bool ceiling){}
            public DoorPlan DoorTactic=new();
        }
        public TestBot Bot=new();public Owner BotOwner=new();public EFT.FakePlayer Player=new();
        private readonly AIGreanageThrowData[] _validThrowsBuffer=new AIGreanageThrowData[6];
        private static readonly AIGreandeAng[] _outdoorAngles=[AIGreandeAng.ang15,AIGreandeAng.ang25,AIGreandeAng.ang35,AIGreandeAng.ang45];
        public bool FriendlyClear=true; public int Throws;private float _maxPower=1,_nextPossibleAttempt;
        private bool CheckFriendlyDistances(Vector3 target)=>FriendlyClear;private float GetThrowBestRange()=>1;
        private Vector3 Randomize(Vector3 pos,Vector3 dir,float dispersion)=>pos;private float GetThrowDispersion(float distance)=>0;
        private float GetHeightJitter(float distance)=>0;private bool TryThrowGrenade(){Throws++;return true;}
        public bool Tick(){Time.time+=.05f;Time.frameCount++;return TryTacticalThrow(Bot.GoalEnemy);}
    }
}
