using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;
using UnityEngine.AI;

namespace UnityEngine
{
    public record struct Vector3(float x, float y, float z)
    {
        public static Vector3 forward => new(0,0,1);
        public float sqrMagnitude => x*x + y*y + z*z;
        public float magnitude => MathF.Sqrt(sqrMagnitude);
        public Vector3 normalized => this * (1f / magnitude);
        public static Vector3 operator +(Vector3 a,Vector3 b) => new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b) => new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator *(Vector3 a,float b) => new(a.x*b,a.y*b,a.z*b);
    }
    public static class Mathf
    {
        public static float Clamp(float x,float min,float max) => Math.Clamp(x,min,max);
        public static float Max(float x,float y) => Math.Max(x,y);
    }
    public static class Time { public static float time; }
    public readonly record struct Quaternion(float angle)
    {
        public static Quaternion Euler(float x,float y,float z) => new(y*MathF.PI/180);
        public static Vector3 operator *(Quaternion q, Vector3 a) => new(
            a.x*MathF.Cos(q.angle)+a.z*MathF.Sin(q.angle),a.y,a.z*MathF.Cos(q.angle)-a.x*MathF.Sin(q.angle));
    }
    public static class Physics
    {
        public static bool Blocked;
        public static bool Linecast(Vector3 start,Vector3 end,int mask) => Blocked;
    }
    public static class LayersMaskController { public const int HighPolyWithTerrainMaskAI=1; }
}
namespace UnityEngine.AI { public class NavMeshPath { public Vector3[] corners; } }

namespace SAIN.SAINComponent.Classes.EnemyClasses
{
    public class Enemy
    {
        public bool IsScavMarksman=true, Seen=true, EnemyKnown=true, IsVisible, CanShoot;
        public float TimeLastSeen=1, VisibleStartTime=-1;
        public string EnemyProfileId="scav";
        public Vector3 Position=new(0,11,0);
        public Vector3? LastKnownPosition => Position;
        public Enemy KnownPlaces => this;
        public Enemy LastKnownPlace => this;
        public Enemy Vision => this;
        public Enemy EnemyPlayer => this;
        public Vector3 EnemyHeadAtPosition() => Position + new Vector3(0,1.5f,0);
    }
}
namespace SAIN.SAINComponent.Classes.Decision
{
    public partial class EnemyDecisionClass
    {
        public Scene Bot = new();
        private Scene BotOwner => Bot;
        private bool ImmediateDanger(Enemy e) => Bot.Pressure;
        private static float Range(Vector3 a,Vector3 b) => (a - new Vector3(b.x,a.y,b.z)).magnitude;
        public bool Select(Enemy e) => _selectedPost = ShouldRepositionForPost(e);
    }
    public sealed class Scene
    {
        public Scene Info => this;
        public Scene Profile => this;
        public Scene Decision => this;
        public Scene Medecine => this;
        public Scene DoorOpener => this;
        public Scene EnemyController => this;
        public Scene Transform => this;
        public Scene WeaponManager => this;
        public Scene Reload => this;
        public Scene Mover => this;
        public List<Enemy> VisibleEnemies = [];
        public ESelfActionType CurrentSelfDecision;
        public ESquadDecision CurrentSquadDecision;
        public ECombatDecision CurrentCombatDecision;
        public bool IsPMC=true, Pressure, Using, Reloading, ProtectEntryPath, Moving, Shortcut, Allowed=true;
        public Vector3 Position = new(0,0,4);
        public Vector3 EyePosition => Position + new Vector3(0,1.6f,0);
        public NavMeshPath Route;
        public int Queries;
        public void Stop() => Moving = false;
        public void Detail(Scene bot,string feature,string stage,object data,string id) {}
        public bool CanGoToPoint(Vector3 to,out NavMeshPath path,bool complete,float radius)
        {
            Queries++;
            path = new() { corners = Shortcut ? [Position,new(0,0,-12),to] : [Position,to] };
            return true;
        }
        public void CancelTacticalRoute(NavMeshPath path) { if (Route == path) Route = null; }
        public object FindTacticalRoute(NavMeshPath path) => Route == path ? Route : null;
        public bool WalkToPointByWay(NavMeshPath path,bool checkSameWay) { Route=path; return true; }
    }
    internal static class TacticalRoleScope { public static bool Supports(Scene b,Enemy e) => b.Allowed; }
    internal static class TacticalIntegration { public static bool Allows(Scene b) => b.Allowed; }
}

namespace SAIN.Classes
{
    internal static class PlayerMovementController
    {
        internal static class Util
        {
            // A distinct offset makes an accidental fallback to the ordinary aim path observable.
            internal static Vector3 CalculateBallisticOffset(Vector3 muzzle, Vector3 target, Vector3 velocity, float speed)
            {
                float time = (target - muzzle).magnitude / speed;
                return velocity * time + new Vector3(0, 4.905f * time * time, 0);
            }
        }
    }
}
