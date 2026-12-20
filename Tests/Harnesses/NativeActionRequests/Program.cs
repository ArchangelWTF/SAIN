Handoff.Api.Verify();
MagazineCase.Recover.Verify();
Lifetime.Verify();
var sim = new Probe();
var selector = sim.bot.BotOwner.WeaponManager.Selector;
var pistol = new Weapon();
selector._nextChangeTime = 31;
sim.bot.CarePending = true;
if (sim.Draw(pistol, 9) || selector._nextChangeTime != 31 || sim._retryAt != 0)
    throw new Exception("A tactical draw touched the selector or retry timer during treatment");
sim.bot.CarePending = false;
if (sim.Draw(pistol, 10) || selector.OnEntry != 0 || selector._nextChangeTime != 0 || sim._retryAt != 13)
    throw new Exception("Rejected holster restored EFT's timer or changed the retry deadline");
selector.After = 75;
if (sim.Draw(pistol, 13) || selector.OnEntry != 0 || selector._nextChangeTime != 75)
    throw new Exception("The mod overwrote the native rejection deadline");
selector.Accept = true;
if (!sim.Draw(pistol, 16) || selector.OnEntry != 0 || selector._nextChangeTime != 75)
    throw new Exception("Accepted native change");
var rifle = new Weapon();
if (!sim.DrawReserve(rifle, 20)) throw new Exception("Reserve request refused");
var old = selector.Pending;
if (!sim.DrawReserve(rifle, 24)) throw new Exception("Second reserve request refused");
old(new Change { Succeed = false });
if (sim.Reserve.Released) throw new Exception("Stale callback cancelled the new request");
Time.time = 25;
selector.Pending(new Change { Succeed = false });
if (!sim.Reserve.Released || sim._retryAt != 28) throw new Exception("Failed draw kept ownership of an empty rifle");
Physics.Blocked = true;
if (sim.Jump() || sim.bot.Mover.Calls != 0 || Physics.LastHeight != .75f) throw new Exception("Low ceiling bypassed");
Physics.Blocked = false;
sim.Clear = false;
if (sim.Jump() || sim.bot.Mover.Calls != 0) throw new Exception("Invalid landing");
sim.Clear = true;
if (sim.Jump() || sim.bot.Mover.Calls != 1) throw new Exception("Refused native mover");
sim.bot.Mover.Accept = true;
if (!sim.Jump() || sim.bot.Mover.Calls != 2) throw new Exception("Accepted native mover");
Console.WriteLine("R69/R32: native draw refusal and timer ownership, low ceiling, landing refusal, mover rejection and acceptance passed.");

partial class Probe
{
    internal BotComponent bot = new();
    string _feature; internal float _retryAt; float _requestedAt; int _drawSequence;
    Weapon _expected, _returnSource; EquipmentSlot _returnSlot;
    private static class ReloadMagazineGain { internal static int Loaded(Weapon source) => 3; }
    private static class RifleReloadCheck
    {
        internal static bool CareHasPriority(BotComponent bot) => bot.CarePending;
    }
    void Report(BotComponent bot, string phase, Weapon target) { }
    public bool Draw(Weapon p, float time) => Draw(bot, p, EquipmentSlot.Holster, "W02", time);
    internal readonly Preparation Reserve = new();
    public bool DrawReserve(Weapon p, float time) => Draw(bot, p, EquipmentSlot.SecondPrimaryWeapon, "W03", time);
    public bool Jump() => TryNativeJump("M14", new());
    internal bool Clear = true;
    const int Mask = 123;
    bool ClearWalk(Vector3 origin, Vector3 landing, out Vector3 sample) { sample = landing; return Clear; }
}
class Weapon { }
class Preparation { public bool Released; public void Clear() => Released = true; }
enum EquipmentSlot { Holster, SecondPrimaryWeapon }
class BotComponent { public bool CarePending; public Player Player = new(); public Owner BotOwner = new(); public Mover Mover = new(); public Transform Transform = new(); public Vector3 Position; }
class Transform { public Vector3 EyePosition; }
record struct Vector3 { public static Vector3 up => new(); }
static class Physics { public static bool Blocked; public static float LastHeight; public static bool Raycast(Vector3 o, Vector3 d, float h, int mask) { LastHeight=h; return Blocked; } }
class Mover { public bool Accept; public int Calls; public bool TryJump() { Calls++; return Accept; } }
class Player { public Hands HandsController = new(); public Inventory Inventory = new(); }
class Hands { public object Item; }
class Inventory { public Equipment Equipment = new(); }
class Equipment { public HandsSlot GetSlot(EquipmentSlot slot) => new(); }
class HandsSlot { public object ContainedItem; }
class Owner { public Manager WeaponManager = new(); }
class Manager { public Selector Selector = new(); }
class Selector {
    public float _nextChangeTime, OnEntry, After; public bool Accept;
    public Action<Change> Pending;
    public bool TryChangeToSlot(EquipmentSlot slot, bool force, Action<Change> callback = null) {
        Pending=callback; OnEntry=_nextChangeTime; _nextChangeTime=After; return Accept;
    }
}
class Change { public bool Succeed; }
static class Time { public static float time; }
