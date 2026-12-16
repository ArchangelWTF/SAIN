using System.Numerics;
enum CombatTactic { Shoot, Cover, Hold, FallBack, Grenade, Flank, Search, Push }
enum ECombatDecision { None, Freeze, Shoot, SeekCover, ThrowGrenade, Search }
enum SAINSoundType { FootStep, Sprint, Other }
enum NavMeshPathStatus { PathComplete, PathPartial }
record Report(SAINSoundType soundType, Vector3 position);
class Grenades { public bool HaveGrenade; }
class Weapons { public Grenades Grenades=new(); }
class Owner { public Weapons WeaponManager=new(); public Medicine Medecine=new(); }
class Medicine { public Aid FirstAid=new(); public Surgery SurgicalKit=new(); }
class Aid { public bool Damaged, HaveSmth2Use; }
class Surgery { public bool HaveWork; }
class Player { public Stock Inventory=new(); }
enum EPlayerItems { Equipment }
class MedKitComponent {}
class Item {
    public MedKitComponent Component;
    public T GetItemComponent<T>() where T : class => Component as T;
}
class MedKit : Item {}
class Stock {
    public int Reads;
    public Item[] Contents=[];
    public IEnumerable<Item> GetPlayerItems(EPlayerItems type) { Reads++; return Contents; }
}
class Data { public bool GrenadeReady; public float Health=1, KnownDistance,PathLength,ContactAge; }
class Rank(params (CombatTactic tactic,double score)[] entries) {
    public int Count => entries.Length;
    public CombatTactic this[int i] => entries[i].tactic;
    public double Score(CombatTactic t) => entries.Single(x=>x.tactic==t).score;
}
class Enemy {
    public Places KnownPlaces=new();
    public string EnemyProfileId="subject";
    public bool IsVisible;
    public float RealDistance=20, TimeSinceLastKnownUpdated;
    public Vector3? LastKnownPosition=Vector3.Zero;
    public Hearing Hearing=new();
    public PathData Path=new();
}
class PathData { public NavMeshPathStatus PathToEnemyStatus; public Vector3[] PathCorners=new Vector3[64]; public int PathCornerCount; }
class Places { public float TimeLastKnownUpdated; }
class Place { public float _timeLastUpdated=1; }
class Settings { public float VisibleCoverMemory=3; }
class BotState { public Player Player=new(); public Decision Decision=new(); public Vector3 Position=Vector3.Zero; }
class Decision { public ECombatDecision CurrentCombatDecision; }
partial class Probe {
    public BotState Bot=new();
    public Owner BotOwner=new();
    public Data c=new();
    public float _holdSince=-1,_bannedHoldStamp=-1,_lastAcceptedAt;
    public readonly Dictionary<CombatTactic,ECombatDecision> Offers=new();
    public List<CombatTactic> Tried=new();
    object known; Settings settings=new(); Place place=new();
    Enemy _acceptedEnemy,_coverIntentEnemy,_lastAccepted,_refusedRouteEnemy;
    CombatTactic _acceptedTactic; ECombatDecision _acceptedDecision,_acceptedHidden;
    public float RefusalStamp => _refusedRouteStamp;
    float _coverIntentUntil,_refusedRouteStamp,_refusedRouteAt; bool _hiddenFallback;
    bool TryExecuteTactic(CombatTactic option, Enemy e, object context, bool visible,bool shotAt,out ECombatDecision decision,out string reason) {
        Tried.Add(option);
        reason="refused";
        return Offers.TryGetValue(option,out decision);
    }
}
static class Time { public static float time; public static int frameCount; }
partial class Care { public BotState Bot=new(); public Frame frame=new(); }
class Frame { public bool Footsteps; }
partial class Route { public BotState Bot=new(); }
namespace SAIN.Components {
    class GameWorldComponent { public static GameWorldComponent Instance; public Journal TacticalJournal; }
    class Journal { public bool Recording; public void Record(object b,string type,string stage,string tactic,float score=0,string target=null,string feature=null,string action=null,object data=null) {} }
}

static class Logger { public static void LogWarning(string message) {} }

enum ESquadDecision { None, Other }
enum ESelfActionType { None, Medical }
class Progress {public void Reset(){}}
partial class Probe
{
    Enemy _tacticalEnemy, _observationEnemy; string _observationFeature;
    ECombatDecision _tacticalChoice,_confirmedChoice; ESquadDecision _nativeSquad; ESelfActionType _nativeSelf;
    internal object _lastReportedCover;
    float _arrivalUntil; bool _yielded,_actualObserved; int _requestFrame;
    Progress _progress=new(); public event Action<string,string,string,string> ActionObserved;
    bool ObservingActions=>ActionObserved!=null;
    public void Request(Enemy e)=>RequestTactic(e,ECombatDecision.SeekCover,"A14-CLIENT");
    void ApplyProposedTactic() {}
    public bool Owns()=>_tacticalEnemy!=null;
}
