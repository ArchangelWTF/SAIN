using System.Collections;
using SAIN.SAINComponent.Classes.EnemyClasses;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace Unity.Collections
{
    public sealed class ReadOnlyAttribute : Attribute;
    public sealed class WriteOnlyAttribute : Attribute;
    public enum Allocator { TempJob }
    public enum NativeArrayOptions { ClearMemory, UninitializedMemory }
    public struct NativeArray<T>(int length, Allocator allocator, NativeArrayOptions options = default)
    {
        private T[] data = new T[length];
        public readonly bool IsCreated => data != null;
        public T this[int index]
        {
            readonly get => data[index];
            set => data[index] = value;
        }
        public void Dispose() => data = null;
    }
}
namespace Unity.Jobs
{
    public interface IJobFor { void Execute(int index); }
    public struct JobHandle
    {
        public static int Completions;
        public void Complete() => Completions++;
    }
}
namespace UnityEngine
{
    public sealed class WaitForSeconds(float seconds)
    {
        public float Seconds { get; } = seconds;
    }

    public struct QueryParameters { public LayerMask layerMask; }
    public readonly record struct RaycastCommand(Vector3 From, Vector3 Direction, QueryParameters Parameters, float Distance)
    {
        public static Collider Result;
        public static readonly List<RaycastCommand> Issued = [];
        public static JobHandle ScheduleBatch(NativeArray<RaycastCommand> commands, NativeArray<RaycastHit> hits, int batch)
        {
            Issued.Add(commands[0]);
            hits[0] = new RaycastHit(Result);
            return default;
        }
    }
    public static class LayersMaskController { public static LayerMask HighPolyWithTerrainMaskAI; }
}
namespace SAIN.Types.Jobs
{
    internal static class PathVisionJob
    {
        internal static RaycastCommand PathRay(Vector3 origin, Vector3 target, QueryParameters query)
        {
            Vector3 delta = target - origin;
            return new RaycastCommand(origin, delta * (1f / delta.magnitude), query, delta.magnitude);
        }
    }
}
namespace EFT
{
    public enum GameStatus { Running, Stopping }
}
namespace SAIN.Components
{
    public class BotManagerBase(BotManagerComponent controller)
    {
        protected BotManagerComponent BotController => controller;
    }
    public class BotManagerComponent
    {
        public readonly BotSpawnController BotSpawnController = new();
        public readonly BotGame BotGame = new();
        public IEnumerator Routine;
        public void StartCoroutine(IEnumerator routine) => Routine = routine;
    }
    public class BotSpawnController { public readonly List<BotComponent> SAINBots = []; }
    public class BotGame { public GameStatus Status; }
    public class ObserverTransform { public Vector3 EyePosition, Position; }
    public class BotComponent
    {
        public bool BotActive = true;
        public readonly EnemyController EnemyController = new();
        public readonly ObserverTransform Transform = new();
    }
    public class EnemyController { public readonly List<Enemy> EnemiesArray = []; }
}
namespace SAIN.SAINComponent.Classes.EnemyClasses
{
    using SAIN.Components;
    public class Enemy
    {
        public bool EnemyKnown = true;
        public readonly KnownPlaces KnownPlaces = new();
        public readonly ObserverTransform EnemyTransform = new();
    }
    public class KnownPlaces { public EnemyPlace LastHeardPlace, LastSeenPlace, LastSquadHeardPlace, LastSquadSeenPlace; }
    public class EnemyPlace(BotComponent observer, Enemy enemy)
    {
        public Vector3 Position;
        public readonly (BotComponent Owner, Enemy OwnerEnemy) PlaceData = (observer, enemy);
        public readonly List<(float ToBot, float ToEnemy)> DistanceUpdates = [];
        public readonly List<bool> VisibilityUpdates = [];
        public void SetDistances(float toBot, float toEnemy, BotComponent owner) => DistanceUpdates.Add((toBot, toEnemy));
        public void SetVisibilityOfPlace(bool visible, BotComponent owner) => VisibilityUpdates.Add(visible);
    }
}
