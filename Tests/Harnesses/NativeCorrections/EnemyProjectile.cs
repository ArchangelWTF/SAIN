using System.Numerics;

internal partial class EnemyProjectile
{
    private class GrenadeSettings { public enum CollisionSounds { normal, smoke } public CollisionSounds CollisionSound; }
    private class Grenade { public GrenadeSettings GrenadeSettings=new(); }
    private class SmokeGrenade:Grenade { }
    private sealed class GrenadeTrackerClass
    {
        public Grenade Grenade;public bool CanReact=true;public float TimeSinceThrown;public Vector3 DangerPoint;
    }
    private enum EGrenadeReaction { None, Scatter }
    private GrenadeTrackerClass DangerGrenade;
    private EGrenadeReaction Reaction;
    private readonly Dictionary<int,GrenadeTrackerClass> EnemyGrenadesList=new();
    private const float GRENADE_REACT_DISTANCE=18;
    private EnemyProjectile Bot => this;
    private Vector3 Position => default;
    private EnemyProjectile GlobalSettings=>this; private EnemyProjectile General=>this;
    private bool ReactToGas=true, UsesPersonalContact=true;
    private static class TacticalRoleScope { public static bool Supports(EnemyProjectile b)=>true; }
    private static class TacticalIntegration { public static bool Allows(EnemyProjectile b)=>true; }
    private static class GasIntegration { internal static EnemyProjectile Provider=new(); }
    private bool Ready=true;
    private Grenade gas;
    private bool AccountsForGas(Grenade g) => ReactToGas && ReferenceEquals(g,gas);
    private void SetReaction(EGrenadeReaction r,float distance)=>Reaction=r;
    private EGrenadeReaction GetReaction()=>EGrenadeReaction.Scatter;
    internal static void Verify(Action<bool,string> check)
    {
        var p=new EnemyProjectile();
        var round=new GrenadeTrackerClass { Grenade=new(), DangerPoint=new(10,0,0) };
        p.EnemyGrenadesList.Add(1,round);
        round.Grenade.GrenadeSettings.CollisionSound=GrenadeSettings.CollisionSounds.smoke;
        p.UpdateDangerGrenade();check(p.DangerGrenade==null,"Smoke collision identifies a mislabeled grenade");
        round.Grenade=p.gas=new SmokeGrenade();round.TimeSinceThrown=4.99f;p.UpdateDangerGrenade();
        check(p.DangerGrenade==round,"Early registered gas canister");
        round.TimeSinceThrown=5;p.UpdateDangerGrenade();check(p.DangerGrenade==null && p.Reaction==EGrenadeReaction.None,"Five-second expiry clears the reaction");
        p.ReactToGas=false;
        foreach(float age in new[]{4.999f,5f,5.001f})
        {round.TimeSinceThrown=age;p.UpdateDangerGrenade();check(p.DangerGrenade==null,"disabled registered gas at the scatter boundary");}
        round.Grenade=new Grenade();
        foreach(float d in new[]{17.99f,18f,18.01f})
        {round.DangerPoint=new(d,0,0);p.UpdateDangerGrenade();check((p.DangerGrenade==round)==(d<18),"Strict danger radius");}
        round.DangerPoint=Vector3.One;p.UpdateDangerGrenade();round.CanReact=false;p.UpdateDangerGrenade();
        check(p.DangerGrenade==null && p.Reaction==EGrenadeReaction.None,"Expired tracker releases the prior order");
    }
}
