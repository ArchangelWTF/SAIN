namespace MagazineCase;
using System.Numerics;

internal partial class Recover
{
    private readonly State _state = new();
    private readonly Actor bot = new();
    private object _dropping;
    private void FinishMagazineTransaction() { Finishes++; _state.Transaction = null; _state.Pending.Clear(); }
    private void FinishMagazineRecovery(string stage,string reason) => throw new Exception(stage);
    private void PauseMagazineRecovery(string reason,bool clear) { _state.Active=false; _state.Token++; if (clear) _state.Pending.Clear(); }
    int Finishes;
    internal static void Verify()
    {
        var probe=new Recover();
        var r=probe._state;
        r.Pending.Item = new(); r.Active=true; r.Path=probe.bot.Mover.ActivePath=new();
        if (!probe.Steer() || probe.bot.Steering.Move!=1 || probe.bot.Steering.Point!=0) throw new Exception("Path gaze");
        probe.bot.Mover.ActivePath=new();
        if (probe.Steer()) throw new Exception("Foreign path");
        r.Path=probe.bot.Mover.ActivePath; r.Arrived=true;
        if (!probe.Steer() || probe.bot.Steering.Point!=1) throw new Exception("Pickup gaze");
        foreach (var urgent in new[]{"combat","meds","reload","grenade"})
        {
            r.Active=true; r.Pending.Item=new(); r.Transaction=Task.CompletedTask;
            probe.bot.Memory.IsUnderFire=urgent=="combat"; probe.bot.Medecine.Using=urgent=="meds";
            probe.bot.Reload.Reloading=urgent=="reload"; probe.bot.Grenades.ThrowindNow=urgent=="grenade";
            if(probe.CanRecover() || r.Active || probe.Finishes!=0) throw new Exception(urgent);
        }
        probe.bot.Grenades.ThrowindNow=false;
        if(probe.CanRecover() || probe.Finishes!=1 || probe.CanRecover()) throw new Exception("Consume transaction once after native hands release");
        foreach(var authority in new[]{"ghost","replica","excluded"})
        {
            r.Active=r.Picking=true; r.Pending.Item=new(); r.Path=new(); int token=r.Token;
            var delayed=new TaskCompletionSource(); r.Transaction=delayed.Task;
            r.PickupCallback=()=>{if(r.Token==token)r.Ready=true;};
            var callback=r.PickupCallback;
            probe.bot.Owned=authority=="excluded"; probe.bot.Eligible=authority!="excluded";
            if(probe.CanRecover()) throw new Exception(authority);
            delayed.SetResult(); callback();
            probe.bot.Owned=probe.bot.Eligible=true;
            if(r.Ready || r.Active || r.Path!=null || r.Pending.Count!=0 || probe.CanRecover() || probe.Finishes!=1)
                throw new Exception("Reacquired stale work: "+authority);
        }
        Console.WriteLine("W11: route and item gaze, four urgent actions, ghost/replica exclusion and late callbacks passed.");
    }
}
enum ECombatDecision { None }
enum ESquadDecision { None }
enum ESelfActionType { None }
static class Time { public static float time => 1; }
static class TacticalRoleScope { public static bool Supports(Actor b)=>b.Eligible; }
static class TacticalIntegration { public static bool Allows(Actor b)=>b.Owned; }
static class SAINPlugin { public static Settings LoadedPreset=new(); }
class Settings
{
    public Settings GlobalSettings=>this; public Settings General=>this; public Settings TacticalLoadout=>this;
    public bool EmergencyReload=true, RecoverMagazine=true; public float MagazineRecoveryDistance=30;
}
class Actor
{
    public Actor BotOwner=>this; public Actor Memory=>this; public Actor Decision=>this; public Actor DoorOpener=>this;
    public Actor Medecine=>this; public Actor WeaponManager=>this; public Actor Reload=>this; public Actor Grenades=>this;
    public Actor Mover=>this; public Actor Steering=>this; public Actor GoalEnemy;
    public bool Owned=true, Eligible=true, IsDead, GameEnding, IsUnderFire, IsVisible, Seen, Using, Reloading, ThrowindNow, Interacting;
    public float TimeSinceSeen; public Vector3 Position; public object ActivePath;
    public ECombatDecision CurrentCombatDecision; public ESquadDecision CurrentSquadDecision; public ESelfActionType CurrentSelfDecision;
    public int Move,Point;
    public bool LookToMovingDirection(){Move++;return true;}
    public void LookToPoint(Vector3 p){Point++;}
}
class State
{
    public Pending Pending=new(); public bool Active,Arrived,Ready,Picking; public object Path,PickupRequestedFrom;
    public Action PickupCallback; public int Token; public Task Transaction; public float TransactionAt;
}
class Pending
{
    public Loot Item;
    public int Count=>Item==null?0:1;
    public void Clear()=>Item=null;
}
class Loot
{
    public object Item=>this; public Loot gameObject=>this; public Loot transform=>this;
    public bool activeInHierarchy=>true; public Vector3 position;
}
