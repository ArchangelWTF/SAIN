using System.Numerics;

internal partial class Edge { public bool OffSampleEdge { get; private set; } }
internal class Lifecycle { public virtual void Init() { } public virtual void Dispose() { } }
internal partial class Impact : Lifecycle
{
    private BotHearingClass _impactSource;
    internal int Hits;
    private void BulletImpacted() => Hits++;
    private void OnBulletFlyBy() { }
}
internal static class PlayerComponent
{
    public static event Action OnBulletFlyBy;
    internal static int Subscribers => OnBulletFlyBy?.GetInvocationList().Length ?? 0;
}
internal class BotManagerComponent { public static BotManagerComponent Instance; internal BotHearingClass BotHearing = new(); }
internal class BotHearingClass { public event Action BulletImpact; internal void Fire() => BulletImpact?.Invoke(); }
internal class Door { internal FakeTransform transform = new(); }
internal class FakeTransform
{
    internal FakeTransform parent;
    internal Vector3 position;
    internal Door Door;
    internal List<FakeTransform> Children = new();
    internal int childCount => Children.Count;
    internal FakeTransform GetChild(int n) => Children[n];
    internal T GetComponent<T>() where T:class => Door as T;
}
internal class Bounds { internal Vector3 center; }
internal class Collider
{
    internal Door ParentDoor;
    internal FakeTransform transform = new();
    internal Bounds bounds = new();
    internal int Probes;
    internal T GetComponentInParent<T>() where T:class { Probes++; return ParentDoor as T; }
}
internal partial class Doors { private readonly Dictionary<Collider,bool> coverDoorParts = new(); }

internal enum ETagStatus { Healthy, BadlyInjured, Dying }
internal enum EPhraseTrigger { OnDeath }
internal static class Time { internal static float time=5; }
internal static class EFTMath { internal static int Rolls; internal static bool Result; internal static bool RandomBool(float chance) { Rolls++; return Result; } }
internal class VoiceActor : Actor
{
    internal Voice Talk=new(); internal Squad Squad=new(); internal Memory Memory=new();
    internal Enemy GoalEnemy=new();
    internal class Enemy { internal Vector3 EnemyPosition=Vector3.One; }
}
internal class Squad { internal bool BotInGroup; }
internal class Voice { internal bool CanTalk=true; internal int Count; internal void Say(EPhraseTrigger trigger) => Count++; }
internal class Memory { internal Health Health=new(); }
internal class Health { internal ETagStatus HealthStatus; }
internal partial class Wounds
{
    internal VoiceActor Bot=new();
    private Actor BotOwner => Bot;
    private bool _rolledThisWound, CanFakeDeath=true;
    private float FakeDeathChance=2, _fakeDeathTimer;
    internal bool Tick()=>ShallFakeDeath();
    internal void Status(ETagStatus status){ Bot.Memory.Health.HealthStatus=status; OnWoundChanged(status); }
}
