using System.Numerics;

internal partial class Edge { public bool OffSampleEdge { get; private set; } }
internal class Lifecycle { public virtual void Init() { } public virtual void Dispose() { } }
internal partial class Impact : Lifecycle
{
    private BotHearingClass _impactSource;
    internal readonly List<object> _pendingImpacts=new(), SoundDataToReactTo=new(), AISoundCachedEvents=new(), AISoundCachedEvents_Conversations=new(),
        AISoundCachedEvents_Gunshots=new(), AISoundCachedEvents_Gunshots_Suppressed=new();
    internal List<object>[] Buffers=>[_pendingImpacts,SoundDataToReactTo,AISoundCachedEvents,AISoundCachedEvents_Conversations,AISoundCachedEvents_Gunshots,AISoundCachedEvents_Gunshots_Suppressed];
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
internal partial class Doors { private readonly Dictionary<Collider,bool> _coverDoorParts = new(); }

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

internal partial class LightProbe
{
    const float LaserTraceDistance=75,LaserPathPointSpacing=5;
    const int LaserHitIndex=0;
    internal class PlayerComponent { public FlashLightClass Flashlight=new(); public Frame Transform=new(); }
    internal class Frame { public Frame WeaponData=>this; public Vector3 FirePort,PointDirection; }
    internal class FlashLightClass { public bool Laser,IRLaser; }
    internal struct RaycastHit { public object collider; public Vector3 point; }
    internal class NativeArray<T>(T[] data) { public int Length=>data.Length; public T this[int i]=>data[i]; }
    private static class Mathf { internal static float Min(float a,float b)=>Math.Min(a,b); }
    public static void Check(Action<bool,string> check)
    {
        foreach(bool ir in new[]{false,true})
        foreach(bool nvg in new[]{false,true})
        foreach(int stop in new[]{0,3,14,75,90})
        {
            var player=new PlayerComponent();
            player.Flashlight.Laser=!ir; player.Flashlight.IRLaser=ir;
            player.Transform.FirePort=Vector3.UnitY;
            player.Transform.PointDirection=Vector3.UnitX*4;
            var hit=new RaycastHit {collider=stop==0?null:new object(),point=Vector3.UnitY+Vector3.UnitX*stop};
            var points=new List<Vector3>();
            AddLaserPathPoints(player,new NativeArray<RaycastHit>([hit]),points);
            int length=stop==0?75:Math.Min(75,stop);
            var expected=Enumerable.Range(1,(length-1)/5).Select(i=>Vector3.UnitY+Vector3.UnitX*(5*i));
            check(points.SequenceEqual(expected),"first surface clips beam, empty projection reaches its cap");
            check(VisibleToObserver(false,!ir,nvg,points.Count)==(points.Count>0 && (!ir||nvg)),
                "IR requires NVG; an empty projection alone cannot explain detection");
        }
    }
}
