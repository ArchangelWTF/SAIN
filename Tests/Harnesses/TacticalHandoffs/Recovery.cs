using SAIN.Layers;
using static Handoffs.Verify;
namespace Handoffs;

internal partial class Recovery
{
    private Vector3? _lastContact=new Vector3(12,0,0), _heardAt;
    internal Vector3? LookPoint;
    private readonly AfterContactWindow _recovery=new();
    private float _lastFight=2, _nextAction, _retryMove, _nextMedicalAttempt;
    private bool _triedReload,_triedCover,_approaching;
    private CoverPoint _lastCombatCover;
    private BotComponent _supporting;
    private string _phase, _feature;
    private NavMeshPath _route;
    private CoverPoint _routeCover;
    private Vector3 _routeTarget;
    private bool MedicalWork(BotComponent bot)=>bot.BotOwner.Medecine.Using || needsKit;
    private bool needsKit;
    private bool Heard(BotComponent bot)=>_heardAt.HasValue;
    private bool Busy(BotComponent bot)=>false;
    private BotComponent FindPatient(BotComponent bot)=>null;
    private void Protect(BotComponent bot,BotComponent mate){}
    private bool NeedsPostCombatReload(Owner owner)=>true;

    public static void Check()
    {
        var actor=new BotComponent();
        var patient=new Recovery();
        patient._recovery.ObserveCombat(0);
        patient._recovery.ObserveCombat(2);
        patient._recovery.LeaveCombat();
        Time.time=3;
        actor.Squad.LeaderComponent=new(){Position=new(28,0,0)};
        patient.Act(actor);
        That(actor.BotOwner.WeaponManager.Reload.MagazineRequests==1 && actor.Mover.Orders.SequenceEqual(["walk"]) &&
            actor.Events.SequenceEqual(["requested reload","regrouping"]), "top-up and regroup share one native tick");
        That(!actor.Events.Contains("reloading"),"a request alone is not a reload");
        actor.Decision.EnemyDecisions.HandedBack=true;
        That(!patient.Available(actor),"a deliberate withdrawal skips post-contact observation");
        actor.Decision.EnemyDecisions.HandedBack=false;
        var old=actor.Mover.LastPath;
        actor.Squad.LeaderComponent.Position=new(32,0,3);
        Time.time=3.25f;
        patient.Act(actor);
        That(!actor.Mover.Paths.ContainsKey(old) && actor.Mover.LastTarget==actor.Squad.LeaderComponent.Position
            && actor.Mover.Orders.SequenceEqual(["walk","cancel","walk"]), "leader moved during top-up");
        var foreign=new NavMeshPath(); actor.Mover.Paths[foreign]=new();
        actor.BotOwner.Medecine.Using=true;
        Time.time=3.26f;
        patient.Act(actor);
        That(actor.Mover.Paths.Count==1 && actor.Mover.Paths.ContainsKey(foreign) &&
            actor.Events[^1]=="treating" && actor.BotOwner.WeaponManager.Reload.MagazineRequests==1,
            "treatment immediately cancels only the owned route");
        actor.BotOwner.Medecine.Using=false;
        actor.Local=false;That(!patient.Available(actor),"external owner");
        actor.Local=true;That(patient.Available(actor),"external owner released");
        actor.Decision.CurrentCombatDecision=ECombatDecision.Combat;That(!patient.Available(actor),"combat preempts regroup");
        actor.Decision.CurrentCombatDecision=ECombatDecision.None;
        actor.Decision.CurrentSelfDecision=ESelfActionType.Reload;That(!patient.Available(actor),"self-action priority");
        actor.Decision.CurrentSelfDecision=ESelfActionType.None;actor.Local=false;That(!patient.Available(actor),"third party reclaimed bot");
        actor.Local=true;Time.time=62;That(!patient.Available(actor),"return to normal objective after window");
        var wounded = new BotComponent();
        var recovering = new Recovery {needsKit=true, _triedReload=true, _lastCombatCover=new CoverPoint {Position=new(6,0,0)}};
        recovering._recovery.ObserveCombat(0);recovering._recovery.ObserveCombat(2);recovering._recovery.LeaveCombat();
        Time.time=12;recovering.Act(wounded);
        That(wounded.Events[^1]=="moving to cover" && !wounded.SelfActions.CheckedThreat.HasValue,"wounded bot starts the saved cover route");
        Time.time=19;recovering.Act(wounded);
        That(wounded.Mover.Paths.Count==1 && !wounded.SelfActions.CheckedThreat.HasValue,"long route remains active beyond the ordinary 14 seconds");
        wounded.Position=wounded.Mover.LastTarget;Time.time=20;recovering.Act(wounded);
        That(wounded.SelfActions.CheckedThreat==recovering._lastContact && !wounded.Events.Contains("requested first aid"),"arrival still checks protection from the last contact");
        wounded.SelfActions.CanTreat=true;Time.time=22;recovering.Act(wounded);
        That(wounded.Events[^1]=="requested first aid" && wounded.Mover.Paths.Count==0,"treatment starts after reaching shelter");
        var refused=new BotComponent();
        var delayed=new Recovery {needsKit=true,_triedReload=true};
        delayed._recovery.ObserveCombat(0);delayed._recovery.ObserveCombat(2);delayed._recovery.LeaveCombat();
        Time.time=3;delayed.Act(refused);
        Time.time=10;delayed.Act(refused);
        That(!delayed.Available(refused),"refused care alone must not extend an expired watch");
        var walker=new BotComponent();
        var moveAid=new Recovery {needsKit=true,_triedReload=true,_lastCombatCover=new CoverPoint {Position=new(8,0,0)}};
        moveAid._recovery.ObserveCombat(0);moveAid._recovery.ObserveCombat(2);moveAid._recovery.LeaveCombat();
        walker.SelfActions.CanTreat=true;
        Time.time=6;moveAid.Act(walker);
        var shelter=walker.Mover.LastPath;
        walker.Cover.Walking=true;
        Time.time=6.5f;moveAid.Act(walker);
        That(walker.Events[^1]=="requested first aid" && walker.SelfActions.CheckedThreat==moveAid._lastContact &&
             walker.Mover.Paths.ContainsKey(shelter),"first aid request preserves the walk to shelter");
        walker.BotOwner.Medecine.Using=walker.BotOwner.Medecine.FirstAid.Using=true;
        Time.time=6.6f;moveAid.Act(walker);
        That(walker.Events[^1]=="treating" && walker.Mover.Paths.ContainsKey(shelter),"keep walking during treatment");
        walker.Position=walker.Mover.LastTarget;
        Time.time=6.7f;moveAid.Act(walker);
        That(walker.Mover.Paths.Count==0 && moveAid._routeCover==null,"stop at shelter, clear medical route ownership");
        foreach(var name in new[]{"PMC","PmcUsec","PmcBear","Assault"})
        {
            var registry=new Registry();registry.Load();var entries=registry.BrainManager.Layers[name];
            That(entries[21]==typeof(AfterContactLayer) && entries[20]==typeof(MagazineRecoveryLayer),
                name+" priorities");
            That(!registry.BrainManager.Layers.ContainsKey("Boss"),name+" no registration spillover");
        }
    }
}
internal class MagazineRecoveryLayer {}
internal class AfterContactLayer {}
internal class BrainRegistry {
    internal Dictionary<string,SortedDictionary<int,Type>> Layers=[];
    public void AddCustomLayer(Type layer,List<string> brains,int priority) {
        foreach(string brain in brains){if(!Layers.ContainsKey(brain))Layers[brain]=[];Layers[brain].Add(priority,layer);}
    }
}
internal partial class Registry {internal BrainRegistry BrainManager=new();}
internal partial class ContactProbe
{
    private BotComponent bot=new();
    private class RelocationState {
        public bool Active=true,Relocation=true;
        public RelocationState Trace=>this;
        public string State="moving";
    }
    private RelocationState Environment=new(),_relocation=new();
    private Enemy _coverContact;
    public static void Check()
    {
        var check=new ContactProbe();var enemy=new Enemy();
        check.bot.DoorTactic.Active=true;
        check._coverContact=enemy;
        That(check.CanContinueRelocation(enemy) && !check.CanContinueRelocation(new Enemy()),"allow assigned relocation for the same contact only");
        check.Environment.Relocation=false;That(!check.CanContinueRelocation(enemy),"turning off the tactic ends the assigned route");
        check.Environment.Relocation=true;
        That(!check.Eligible(enemy) && check.Eligible(enemy,true),"door reservation blocks admission but preserves relocation");
        check.bot.BotOwner.DoorOpener.Interacting=true;
        That(!check.Eligible(enemy,true),"physical door interaction preempts path");
        check.bot.BotOwner.DoorOpener.Interacting=false;
        check.bot.BotOwner.WeaponManager.Grenades.ThrowindNow=true;
        check.bot.Player.HandsController.Item=new object();
        That(!check.Eligible(enemy,true) && check.Eligible(enemy,true,true),"only own throw may continue with occupied hands");
        check.bot.Player.HandsController=new MedHands();
        That(!check.Eligible(enemy,true,true),"own grenade cannot override medical hands");
        check.bot.Player.HandsController=new Hands();
        check.bot.BotOwner.WeaponManager.Selector.IsChanging=true;
        That(!check.Eligible(enemy,true,true),"own grenade cannot override a weapon switch");
        check.bot.BotOwner.WeaponManager.Selector.IsChanging=false;
        check.bot.Local=false;That(!check.Eligible(enemy,true,true),"takeover during own throw");
        check.bot.Local=true;check.bot.Decision.CurrentSelfDecision=ESelfActionType.Reload;
        That(!check.Eligible(enemy,true,true),"self-action interrupts throw");
    }
}
internal partial class Shooting
{
    internal class EnemySet {public List<Enemy> VisibleEnemies=[];}
    internal class AimState {public void LoseAimTarget(){}}
    internal class Shooter {public EnemySet EnemyController=new();public AimState Aim=new();}
    private Shooter Bot=new();
    private void UpdateADS(Enemy e){}
    private bool AimAndShootAtEnemy(Enemy e,Shooter bot)=>e?.IsVisible==true;
    private Enemy CheckEnemiesForShootableTargets(List<Enemy> enemies)=>enemies.FirstOrDefault(e=>e.IsVisible);
    public static void Check(){
        var probe=new Shooting(); var primary=new Enemy(); var secondary=new Enemy{IsVisible=true};
        probe.Bot.EnemyController.VisibleEnemies.Add(secondary);
        That(probe.GetEnemyToShoot(primary)==secondary,"native shooter finds secondary while primary hidden");
        primary.IsVisible=true; That(probe.GetEnemyToShoot(primary)==primary,"primary still has priority");
    }
}
