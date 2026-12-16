using System.Collections;
using System.Runtime.CompilerServices;

static class Lifetime
{
    internal static void Verify()
    {
        var host = new Dispatch();
        var client = new Dispatch();
        var a = Singleton<GlobalEventDispatcher>.Instance = new();
        var hostBot = new Recipient(); var replicaBot = new Recipient();
        hostBot.Attach(host.GrenadeController);
        hostBot.Attach(host.GrenadeController);
        replicaBot.Attach(client.GrenadeController);
        replicaBot.Attach(client.GrenadeController);
        _ = host.BotEventHandler; _ = client.BotEventHandler;
        a.Throw(); a.Explode();
        if (hostBot.Throws != 1 || hostBot.Explosions != 1 || replicaBot.Throws != 1) throw new Exception("Duplicate or missing event at startup");
        var b = Singleton<GlobalEventDispatcher>.Instance = new();
        _ = host.BotEventHandler; _ = client.BotEventHandler;
        a.Throw(); b.Throw();
        if (hostBot.Throws != 2 || replicaBot.Throws != 2) throw new Exception("Replaced dispatcher remained active");
        replicaBot.Attach(null); hostBot.Attach(null); b.Throw();
        if (hostBot.Throws != 2 || replicaBot.Throws != 2) throw new Exception("Disposed subscriber");
        var refs = Enumerable.Range(0,24).Select(ReleaseScan).ToArray();
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        if (refs.Any(x=>x.IsAlive)) throw new Exception("Iterator retained a former scan");
        Console.WriteLine("R126/R132: first and replaced dispatchers, single subscription per bot; 24 suspended scans released.");
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference ReleaseScan(int cycle)
    {
        var scan = new Scan(); scan.LookForCover(); scan.LookForCover();
        var weak = new WeakReference(scan.Held);
        scan.FailStop = cycle % 2 == 0;
        try { scan.StopLooking(); } catch (IOException) when (scan.FailStop) { }
        scan.StopLooking();
        if (scan.Starts != 1 || scan.Finished != 1 || scan.Held!=null || scan._results.Count!=0)
            throw new Exception("Coroutine state retained or double-disposed");
        return weak;
    }
}
enum ECoverFinderStatus { None }
partial class Scan
{
    public readonly List<object> _results = new();
    public bool FailStop; public int Starts, Finished; public IEnumerator Held;
    ECoverFinderStatus CurrentStatus; IEnumerator _findCoverIterator;
    IEnumerator FindCoverLoop() { try { _results.Add(new()); yield return null; } finally { Finished++; } }
    void StartCoroutine(IEnumerator it) { Starts++; Held = it; Held.MoveNext(); }
    void StopCoroutine(IEnumerator it) { if (!ReferenceEquals(it,Held)) throw new Exception(); Held = null; if (FailStop) throw new IOException(); }
}
static class Singleton<T> { public static T Instance; }
partial class Dispatch { bool _disposing; public GrenadeController GrenadeController = new(); }
class GlobalEventDispatcher
{
    public event Action OnGrenadeThrow, OnGrenadeExplosive;
    public void Throw() => OnGrenadeThrow?.Invoke();
    public void Explode() => OnGrenadeExplosive?.Invoke();
}
partial class GrenadeController
{
    public event Action OnBotGrenadeThrown, OnProjectileExploded, OnGrenadeCollision, OnGrenadeDangerUpdated;
    void GrenadeThrown() => OnBotGrenadeThrown?.Invoke();
    void GrenadeExplosion() => OnProjectileExploded?.Invoke();
}
partial class Recipient
{
    GrenadeController grenadeController;
    public int Throws, Explosions;
    public void Attach(GrenadeController current) => BindGrenadeController(current);
    void ObservedGrenadeThrown() => Throws++;
    void OwnProjectileExploded() => Explosions++;
    void GrenadeCollision() { } void GrenadeDangerUpdated() { }
}
