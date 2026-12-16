using EFT;
using SAIN.Components;
using SAIN.Components.BotController;
using SAIN.Patches.GameWorld;

var firstEligibility = new SAIN.RaidBotEligibility();
var secondEligibility = new SAIN.RaidBotEligibility();
var original = new EligibilityPlayer("pmc");
var revivedPlayer = new EligibilityPlayer("pmc");
firstEligibility.Remember(original, true);
Require(firstEligibility.TryGet(original, out bool originalExcluded) && originalExcluded, "original exclusion");
Action<IPlayer> delayed = original.CaptureRemoval();
firstEligibility.Remember(revivedPlayer, false);
Require(original.Subscribers == 0 && !firstEligibility.TryGet(original, out _), "old player kept a subscription or inherited the replacement's answer");
delayed(original);
Require(firstEligibility.IsEnabled("pmc") && revivedPlayer.Subscribers == 1, "late death invalidated replacement eligibility");
var nextRaidPlayer = new EligibilityPlayer("pmc");
secondEligibility.Remember(nextRaidPlayer, false);
firstEligibility.Clear();
Require(revivedPlayer.Subscribers == 0 && secondEligibility.IsEnabled("pmc"), "old world cleared the next world's eligibility");
nextRaidPlayer.Die();
Require(nextRaidPlayer.Subscribers == 0 && !secondEligibility.IsEnabled("pmc"), "death did not release eligibility");
var oldGame = new EFT.GameWorld();
var newGame = new EFT.GameWorld();
oldGame.Component = new GameWorldComponent { GameWorld = oldGame };
newGame.Component = new GameWorldComponent { GameWorld = newGame };
DisposeGameWorldPatch.Prefix(oldGame);
Require(oldGame.Component.Calls == 1 && newGame.Component.Calls == 0, "teardown was delivered to the wrong game world");
oldGame.Component = newGame.Component;
DisposeGameWorldPatch.Prefix(oldGame);
Require(newGame.Component.Calls == 0, "teardown accepted a mismatched world");
DisposeGameWorldPatch.Prefix(new EFT.GameWorld());

CheckReplacement(new GameWorldComponent(),new GameWorldComponent());
CheckReplacement(new BotManagerComponent(),new BotManagerComponent());
CheckReplacement(new WeatherOwner(),new WeatherOwner());
static void CheckReplacement<T>(T previous,T next) where T:class
{
    ActiveRaidOwner<T>.Set(previous);
    ActiveRaidOwner<T>.Set(next);
    ActiveRaidOwner<T>.Release(previous);
    Require(ReferenceEquals(ActiveRaidOwner<T>.Current,next),"a stale teardown removed the current "+typeof(T).Name);
    ActiveRaidOwner<T>.Release(next);
    Require(ActiveRaidOwner<T>.Current==null,"owner survived end of second raid");
}
var firstWorld = new BotManagerComponent();
var oldRegistry = new BotSpawnController(firstWorld);
var oldSpawner = new BotSpawner();
oldRegistry.Subscribe(oldSpawner);
var replacementSpawner = new BotSpawner();
oldRegistry.Subscribe(replacementSpawner);
var old = new BotOwner("pmc");
oldRegistry.AddBot(old);
var first = oldRegistry.GetSAIN(old);
int removals = 0;
oldRegistry.OnBotRemoved += _ => removals++;
oldSpawner.Remove(old);
Require(first.Disposals == 0, "an unsubscribed spawner removed a bot");
var revived = new BotOwner("pmc");
oldRegistry.AddBot(revived);
var second = oldRegistry.GetSAIN(revived);
Require(oldRegistry.GetSAIN(old) == null, "lookup by retired actor returned its replacement");
Require(first.Disposals == 1 && removals == 1 && oldRegistry.SAINBots.Count == 1, "replacement cleanup");
oldRegistry.RemoveBot(old);
Require(ReferenceEquals(second, oldRegistry.GetSAIN(revived)), "late death removed revived instance");
replacementSpawner.Remove(revived);
revived.LeaveData.Leave(revived);
Require(second.Disposals == 1 && removals == 2, "duplicate native removal events");
Require(oldRegistry.BotGroup1.Count + oldRegistry.BotGroup2.Count == 0, "retained bot group");
oldRegistry.AddBot(new BotOwner("last"));
oldRegistry.AddBot(new BotOwner("other"));
var remaining = oldRegistry.SAINBots.ToArray();
int afterFailure = 0;
oldRegistry.OnBotRemoved += _ => throw new InvalidOperationException("test observer");
oldRegistry.OnBotRemoved += _ => afterFailure++;
var nextWorld = new BotManagerComponent();
var nextRegistry = new BotSpawnController(nextWorld);
var next = new BotOwner("last");
nextRegistry.AddBot(next);
oldRegistry.Dispose();
Require(afterFailure == remaining.Length && remaining.All(b => b.Disposals == 1), "failing observer prevented later cleanup");
Require(Logger.Errors.Count == remaining.Length, "observer errors were not reported");
Require(ReferenceEquals(BotSpawnController.Instance, nextRegistry), "old teardown cleared new registry");
Require(nextRegistry.GetSAIN(next).Disposals == 0, "old teardown disposed the new raid's PMC");
Require(firstWorld.SAINGameWorld.PlayerTracker.Subscribers == 0 && replacementSpawner.Subscribers == 0, "outgoing event subscriptions");
nextRegistry.Dispose();
Require(BotSpawnController.Instance == null && nextRegistry.SAINBots.Count == 0, "active teardown");
var released = Enumerable.Range(0, 24).SelectMany(ReleaseWorld).ToArray();
GC.Collect();
GC.WaitForPendingFinalizers();
GC.Collect();
Require(released.All(r => !r.IsAlive), "Disposed worlds or bots are retained by a static or an event");
Console.WriteLine("24 consecutive worlds, including repeated disposal and a throwing observer, released their bot and registry.");
Console.WriteLine("Passed native bot replacement, stale callback, repeated removal and consecutive raid cleanup");
static void Require(bool ok, string detail) { if (!ok) throw new Exception(detail); }

[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
static WeakReference[] ReleaseWorld(int i)
{
    var world = new BotManagerComponent();
    var registry = new BotSpawnController(world);
    var spawner = new BotSpawner();
    registry.Subscribe(spawner);
    var actor = new BotOwner("pmc");
    registry.AddBot(actor);
    var refs = new[] {new WeakReference(world), new WeakReference(registry), new WeakReference(registry.GetSAIN(actor))};
    registry.OnBotRemoved += _ => throw new InvalidOperationException("observer " + i);
    registry.Dispose();
    registry.Dispose();
    spawner.Remove(actor);
    Require(spawner.Subscribers == 0 && world.SAINGameWorld.PlayerTracker.Subscribers == 0, "old subscriptions");
    return refs;
}
internal sealed class WeatherOwner {}
namespace EFT
{
    public interface IPlayer
    {
        string ProfileId { get; }
        event Action<IPlayer> OnIPlayerDeadOrUnspawn;
    }
    public sealed class EligibilityPlayer(string id) : IPlayer
    {
        public string ProfileId => id;
        public event Action<IPlayer> OnIPlayerDeadOrUnspawn;
        public int Subscribers => OnIPlayerDeadOrUnspawn?.GetInvocationList().Length ?? 0;
        public Action<IPlayer> CaptureRemoval() => OnIPlayerDeadOrUnspawn;
        public void Die() => OnIPlayerDeadOrUnspawn?.Invoke(this);
    }
    public class GameWorld
    {
        public GameWorldComponent Component;
        public void Dispose() { }
        public bool TryGetComponent<T>(out T component) where T : class
        {
            component = Component as T;
            return component != null;
        }
    }
    public enum WildSpawnType { assault }
    public enum GameStatus { Starting, SoftStopping, Stopping, Stopped }
    public class FakeGame { public GameStatus Status; }
    public class BotSpawner
    {
        public event Action<BotOwner> OnBotRemoved;
        public int Subscribers => OnBotRemoved?.GetInvocationList().Length ?? 0;
        public void Remove(BotOwner bot) => OnBotRemoved?.Invoke(bot);
    }
    public class LeaveEvents { public event Action<BotOwner> OnLeave; public void Leave(BotOwner bot) => OnLeave?.Invoke(bot); }
    public class BotOwner(string id)
    {
        public string ProfileId => id;
        public UnityEngine.GameObject gameObject = new();
        public LeaveEvents LeaveData = new();
        public bool TryGetComponent<T>(out T component) where T : class => gameObject.TryGetComponent(out component);
    }
}
namespace UnityEngine
{
    public class GameObject
    {
        readonly Dictionary<Type, object> components = new();
        public T GetComponent<T>() where T : class, new() => TryGetComponent<T>(out var value) ? value : AddComponent<T>();
        public T AddComponent<T>() where T : new() { var x = new T(); components[typeof(T)] = x; return x; }
        public bool TryGetComponent<T>(out T component) where T : class
        { components.TryGetValue(typeof(T), out var x); component = x as T; return component != null; }
    }
}
namespace SAIN.Components.PlayerComponentSpace
{
    public class PlayerComponent
    {
        public BotOwner BotOwner;
        public void InitializeBotOwner(BotOwner bot) => BotOwner = bot;
        public void InitializeBotComponent(BotComponent bot) { }
    }
}
namespace SAIN.Components
{
    using SAIN.Components.PlayerComponentSpace;
    public class GameWorldComponent
    {
        public EFT.GameWorld GameWorld;
        public int Calls;
        public void DestroyComponent() => Calls++;
    }
    public class Tracker
    {
        public event Action<string, PlayerComponent> OnPlayerRemoved;
        public int Subscribers => OnPlayerRemoved?.GetInvocationList().Length ?? 0;
    }
    public class World { public Tracker PlayerTracker = new(); }
    public class BotManagerComponent { public World SAINGameWorld = new(); public FakeGame BotGame = new(); }
    public class BotManagerBase(BotManagerComponent owner)
    { public BotManagerComponent BotController => owner; public World SAINGameWorld => owner.SAINGameWorld; }
    public class BotComponent
    {
        public string ProfileId => BotOwner.ProfileId;
        public BotOwner BotOwner;
        public PlayerComponent PlayerComponent = new();
        public event Action<BotComponent> OnBotActivated;
        public void ActivateIfBotActive(BotOwner bot) { BotOwner = bot; OnBotActivated?.Invoke(this); }
        public int Disposals;
        public void Dispose() => Disposals++;
    }
    static class SAINEnableClass { public static bool IsSAINDisabledForBot(BotOwner owner) => false; }
    static class Logger
    {
        internal static readonly List<object> Errors = [];
        public static void LogError(object msg) => Errors.Add(msg);
    }
}
namespace SPT.Reflection.Patching
{
    public abstract class ModulePatch { protected abstract System.Reflection.MethodBase GetTargetMethod(); }
    public class PatchPrefixAttribute : Attribute { }
}
namespace HarmonyLib
{
    public static class AccessTools
    {
        public static System.Reflection.MethodInfo Method(Type type, string name) => type.GetMethod(name);
    }
}
namespace Newtonsoft.Json { class JsonConvert { public static T DeserializeObject<T>(string json) => default; } }
namespace SAIN.Preset.Server { static class ServerDataClient { public static string GetBotTypeExclusions() => "[]"; } }
namespace SAIN.Preset.Shared.Enums { public enum ESainWildSpawnType { assault } }
namespace SAIN.Extensions
{
    static class Extensions
    {
        public static WildSpawnType ToEft(this SAIN.Preset.Shared.Enums.ESainWildSpawnType type) => default;
        public static bool IsNullOrEmpty(this string value) => string.IsNullOrEmpty(value);
    }
}
