using static Handoffs.Verify;
namespace Handoffs;
internal class Session {
    public Enemy Enemy=new();
    public bool Extended,Pushing,Arrived,BackDoor;
    public Vector3 Target,Look,Doorway,HoldSpot;
    public NavMeshPath Route;
    public float StartTime,NextMoveOrder,ArriveTime,HoldPose;
}
internal class ManeuverPlan {
    public List<BotComponent> Suppressors=[];
    public bool Done,FlankerStarted; public string DoneWhy;
    public bool Includes(BotComponent b)=>Suppressors.Contains(b);
}
internal class Frame {
    public float RouteDistance(Vector3[] corners,int limit)=>0;
}
internal partial class SquadProbe
{
    private const float ARRIVE_DIST=.8f;
    private readonly BotComponent Bot=new();
    private Owner BotOwner=>Bot.BotOwner;
    private readonly Config Settings=new();
    private Frame _selectedFrame=new();
    private Session _session;
    private bool AllowDoor;
    private bool EntrySearchPaused;
    private float _nextDecisionTime;
    private string Ended;
    private Vector3 Reference;
    private List<Vector3> _candidates=[];
    private static readonly float[] _ringScales=[1,.7f,.45f], _sidesteps=[3,6,9,12];
    private bool EntryUsable(bool open)=>AllowDoor;
    private static Vector3 Point(Vector3 p)=>p;
    private void End(string why)=>Ended=why;
    private void Start(EMode mode,Enemy e,Vector3 position,Vector3 look,BotComponent mate)
        =>_session=new(){Enemy=e, Target=position,Look=look};
    private bool FindOtherEntrance(Vector3 enemy,BotComponent mate,out Vector3 hold,out Vector3 door)
        {hold=enemy+new Vector3(2,0,1);door=enemy;return AllowDoor;}
    private bool FindAnglePoint(Enemy e,Vector3 enemy,Vector3 reference,out Vector3 point,out string why,bool indoor,out float pose)
    {
        Reference=reference;BuildAngles(enemy,reference,indoor);
        pose=.8f;why="";return SampleNav(_candidates[0],out point);
    }
    public static void Check()
    {
        foreach (float floor in new[]{0f,9f}) {
            var p=new SquadProbe();
            p.Bot.Position=new(11,floor+3,2); p.Bot.Player.Environment=EnvironmentType.Indoor;
            var target=new Enemy{EnemyPosition=new(0,floor,0)};var mate=new BotComponent{Position=new(4,floor,2), GoalEnemy=target};
            p.Bot.Squad.Members["mate"]=mate;
            That(!p.TryStartCrossfire(target,target.EnemyPosition,out var reason) && reason=="noTeammateEngaging","no support sight");
            target.IsVisible=true;
            p.Settings.Crossfire=false;That(!p.Offer(target,target.EnemyPosition,out _),"disabled crossfire ignores the visible supporting contact");
            p.Settings.Crossfire=true;That(p.Offer(target,target.EnemyPosition,out _),"enabled crossfire accepts the same contact");
            That(p.TryStartCrossfire(target,target.EnemyPosition,out reason) && reason=="crossfire" &&
                p._session.Target.y==floor && p.Reference==mate.Position,"failed alternative door allows an ordinary angle on enemy floor");
            That(p._candidates.Take(p._candidates.Count-8).All(v=>Math.Abs(v.y-floor)<.001f) &&
                p._candidates.TakeLast(8).All(v=>v.y==p.Bot.Position.y) &&
                Math.Abs((p._candidates[0]-target.EnemyPosition).magnitude-4)<.001f,"flat ring and sidesteps use distinct origins");
            NavMesh.FloorOffset=1.75f;That(!p.TryStartCrossfire(target,target.EnemyPosition,out _),"nearby nav on wrong storey");
            NavMesh.FloorOffset=0;p.EntrySearchPaused=true;
            That(!p.TryStartCrossfire(target,target.EnemyPosition,out reason) && reason=="searchingEntrances","unfinished entrance search waits before taking an angle");
            p.EntrySearchPaused=false;p.AllowDoor=true;
            That(p.TryStartCrossfire(target,target.EnemyPosition,out reason) && reason=="crossfireBackDoor" && p._session.BackDoor,"secondary entrance first");
            var support2=new BotComponent{Position=new(0,floor,8)};
            p.Bot.Squad.Members["second"]=support2;
            var plan=new ManeuverPlan{Suppressors=[mate,support2]};
            That(p.StartFlank(plan,target,target.EnemyPosition,out _) && plan.FlankerStarted &&
                p.Reference==(mate.Position+support2.Position)/2,"assigned flanker keeps moving when support sees target again");
            var s=p._session; s.Doorway=new(0,floor,0);s.HoldSpot=new(-2,floor,0);
            s.Enemy.KnownPlaces.LastKnownPosition=new(1,floor,0);
            s.Enemy.TimeSinceLastKnownUpdated=7.999f;
            p.Settings.CrossfireBackDoorPush=false;
            That(p.BackDoorTimeUp(s,20)&&s.Extended && !p.BackDoorTimeUp(s,35),"one fresh extension only");
            s.Extended=false;s.Enemy.TimeSinceLastKnownUpdated=8;
            That(!p.BackDoorTimeUp(s,35)&&!s.Extended,"eight seconds is stale for renewal");
            p.Settings.CrossfireBackDoorPush=true;
            s.Enemy.KnownPlaces.LastKnownPosition=new(1,floor+3,0);
            That(!p.BackDoorTimeUp(s,35)&&!s.Pushing,"other floor cannot start entry");
            s.Enemy.KnownPlaces.LastKnownPosition=new(1,floor,0);p.Bot.Mover.CanReach=false;
            That(!p.BackDoorTimeUp(s,35)&&!s.Pushing,"no reachable interior destination");
            p.Bot.Mover.CanReach=true;
            That(p.BackDoorTimeUp(s,35)&&s.Pushing && s.Target.y==floor,"accessible entry");
            p.Bot.Mover.Accept=false;p.OrderSquadMove(s);
            That(p.Ended=="moveRefused" && s.Route==null,"refusal leaves no path");
            p.Bot.Mover.Accept=true;p.OrderSquadMove(s);
            That(p.Bot.Mover.Orders[^1]=="run" && s.Route==p.Bot.Mover.LastPath,"accepted sprint");
            var owned=p.Bot.Mover.FindTacticalRoute(s.Route);p.OrderSquadMove(s);
            That(owned.Renewals==1 && p.Bot.Mover.Orders.Count==2,"renew sprint on owned route only");
            p.Bot.Mover.Paths.Remove(s.Route);p.OrderSquadMove(s);
            That(p.Ended=="routeInterrupted" && owned.Renewals==1,"lost route ends entry");
        }
    }
}
