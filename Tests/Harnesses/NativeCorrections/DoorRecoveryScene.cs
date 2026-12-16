using System.Numerics;
using System.Runtime.CompilerServices;

internal partial class DoorRecoveryScene
{
    internal sealed class Entity
    {
        public Vector3 Position;
        public Entity Cover => this;
        public object CoverInUse;
        public List<Entity> CoverPoints = new();
    }
    private sealed class GameWorld { public List<Entity> AllAlivePlayersList = new(); }
    internal sealed class BotPathDataManual { public int CurrentIndex; public List<Entity> PathCorners = new(); }
    private sealed class StampTime { public float Time; }
    private readonly ConditionalWeakTable<BotPathDataManual,StampTime> _pathTimes = new();
    private const float ClearanceSquared=4,PathRangeSquared=6.25f;
    private readonly List<(float time,Vector3 middle)> _cuts = new();
    private int _repaths;
    private static class Mathf { internal static float Clamp01(float n)=>Math.Clamp(n,0,1); }
    private static class Time { public static float time; }
    private enum NavMeshPathStatus { PathInvalid, PathComplete }
    private sealed class Enemy { public bool IsVisible; public Enemy Path=>this; public NavMeshPathStatus PathToEnemyStatus; }
    private sealed class EnemyList { public float LastShot=float.NegativeInfinity; }
    private readonly Entity Bot = new();
    private float _noCoverSince=-1f,_noCoverLast=-10f,_noCoverBan;
    private static bool UnderEffectiveFire(EnemyList known,float age) => Time.time-known.LastShot<age;
    internal static void Verify(Action<bool,string> check)
    {
        var scene=new DoorRecoveryScene();
        var actor=new Entity();
        var world=new GameWorld(); world.AllAlivePlayersList.Add(actor);
        var path=new BotPathDataManual();path.PathCorners.Add(new(){Position=Vector3.UnitX*5});
        var start=Vector3.UnitX*-5;
        scene.Stamp(path,1);
        foreach (float distance in new[]{1.99f,2f,2.01f})
        {
            actor.Position=Vector3.UnitX*distance;
            check(SomeoneNear(Vector3.Zero,world)==(distance<2),"Open leaf strict two metre boundary");
        }
        check(!scene.CrossesNewCut(path,start,3),"Waiting leaf leaves the route valid");
        scene._cuts.Add((3,Vector3.Zero));
        check(!scene.CrossesNewCut(path,start,3) && scene.CrossesNewCut(path,start,4),"Crossing route invalid on the following tick");
        scene.Stamp(path,4);
        check(!scene.CrossesNewCut(path,start,5),"Recalculated route remains valid");
        var enemy=new Enemy(); var known=new EnemyList();
        bool Hold(float now) { Time.time=now;return scene.HoldWithoutCover(enemy,known); }
        for(int i=1;i<=30;i++) check(Hold(i),"Continuous freeze within 30 seconds");
        check(!Hold(31) && !Hold(50.99f) && Hold(51),"Thirty-second limit and twenty-second rest");
        known.LastShot=51; check(!Hold(52),"Recent shot yields control");
        enemy.PathToEnemyStatus=NavMeshPathStatus.PathComplete;
        check(!Hold(57),"Found path ends fallback");
    }
}
