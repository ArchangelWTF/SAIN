using SAIN.Components;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.Mover;
using UnityEngine;
using UnityEngine.AI;

namespace UnityEngine
{
    public static class Time
    {
        public static float time;
        public static double timeAsDouble => time;
        public static int frameCount;
        public static void Advance(float seconds) { time += seconds; frameCount++; }
    }
    public struct Vector3(float x, float y, float z)
    {
        public float x = x, y = y, z = z;
        public static Vector3 up => new(0, 1, 0);
        public readonly float sqrMagnitude => x * x + y * y + z * z;
        public static float Distance(Vector3 a, Vector3 b) => MathF.Sqrt((a - b).sqrMagnitude);
        public void Normalize()
        {
            float length = MathF.Sqrt(sqrMagnitude);
            if (length > 0) this *= 1f / length;
        }
        public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x+b.x, a.y+b.y, a.z+b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.x-b.x, a.y-b.y, a.z-b.z);
        public static Vector3 operator *(Vector3 a, float b) => new(a.x*b, a.y*b, a.z*b);
    }
    public enum QueryTriggerInteraction { Ignore }
    public static class Physics
    {
        public static bool Covered;
        public static bool Linecast(Vector3 a, Vector3 b, int mask, QueryTriggerInteraction trigger) => Covered;
    }
}
namespace UnityEngine.AI
{
    public enum NavMeshPathStatus { PathComplete, PathInvalid }
    public class NavMeshPath { public Vector3[] corners; public NavMeshPathStatus status; }
    public struct NavMeshHit { public Vector3 position; }
    public static class NavMesh
    {
        public const int AllAreas = -1;
        public static bool SamplePosition(Vector3 at, out NavMeshHit hit, float radius, int mask)
        {
            hit = new() { position = at };
            return true;
        }
        public static bool CalculatePath(Vector3 start, Vector3 end, int mask, NavMeshPath path)
        {
            path.corners = [start, end];
            path.status = NavMeshPathStatus.PathComplete;
            return true;
        }
        public static bool Raycast(Vector3 a, Vector3 b, out NavMeshHit hit, int mask)
        {
            hit = default;
            return false;
        }
    }
}
public static class LayersMaskController { public const int HighPolyWithTerrainMask = 1; }
namespace SAIN.SAINComponent.Classes.Mover
{
    public interface IBotPathData
    {
        NavMeshPathStatus PathStatus { get; }
        Vector3[] PathPoints { get; }
        int CurrentIndex { get; }
    }
    internal sealed class TestPath(NavMeshPath path) : IBotPathData
    {
        public NavMeshPathStatus PathStatus => path.status;
        public Vector3[] PathPoints => path.corners;
        public int CurrentIndex => 1;
    }
}
namespace SAIN.Components
{
    public class TestMover
    {
        private readonly Dictionary<NavMeshPath, IBotPathData> routes = [];
        public bool Moving => routes.Count > 0;
        public bool WalkToPointByWay(NavMeshPath path, bool walk, float distance, bool crawl)
        {
            routes.Add(path, new TestPath(path));
            return true;
        }
        public IBotPathData FindTacticalRoute(NavMeshPath path) => routes.GetValueOrDefault(path);
        public void CancelTacticalRoute(NavMeshPath path) => routes.Remove(path);
    }
}
namespace SAIN.SAINComponent.Classes.Tactics
{
    internal static class DoorEntryClearance
    {
        internal static bool IsMovementClear(object player, Vector3 from, Vector3 to) => true;
    }
    public partial class DoorTacticClass
    {
        private DoorRecoveryWindow _retreat;
        private int _emergencyDoorId = 52;
        private readonly BotComponent Bot;
        private object Player => Bot;
        private readonly SettingsInput Settings = new();
        private class SettingsInput { internal float EmergencyMaxPath = 8f; }
        internal bool HasReadyWeapon;
        internal bool Active => _recovery != null;
        internal readonly List<string> Observations = [];
        internal DoorTacticClass(BotComponent bot) => Bot = bot;

        // The raid covers the acquisition. Inject that single established condition and exercise
        // the production planner, callback and native decision manager on subsequent ticks.
        internal void BeginRecoveredEpisode()
        {
            _recovery = new RecoveryMove { Enemy = Bot.GoalEnemy, Origin = Bot.Position, Contact = new(0,0,1) };
            _retreat = new DoorRecoveryWindow(Time.time, 3f, .5f);
        }
        internal ECombatDecision ChooseFromExistingEpisode() => PlanRecovery() ? RecoveryDecision : ECombatDecision.None;
        private void Record(string action, int doorId) => Observations.Add(action);
    }
}
