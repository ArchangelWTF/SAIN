using SAIN;
using SAIN.Components;
using SAIN.Components.BotComponentSpace.Classes.EnemyClasses;
using SAIN.Layers.Combat.Squad;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.Models.Preset.Personalities;
using SAIN.SAINComponent.Classes.SquadPlay;
using UnityEngine;

int checks=0;
void Check(bool ok,string reason) { if (!ok) throw new Exception(reason); checks++; }
var world=GameWorldComponent.Instance;
var log=world.TacticalJournal.Entries;
var rooms=world.Doors.TacticalRooms;
(SquadSiege,BotComponent,BotComponent) Setup()
{
    Time.time=0; log.Clear(); rooms.Complete=true;
    SAINPlugin.LoadedPreset.GlobalSettings.General.WatchBuildingExits=true;
    var a=new BotComponent("a"); var b=new BotComponent("b") {Squad=a.Squad};
    var group=a.Squad.SquadInfo;
    group.LeaderComponent=a;
    a.Position=a.Transform.EyePosition=new(-4,0,0);
    b.Position=b.Transform.EyePosition=new(4,0,0);
    a.Info.Personality=EPersonality.Normal;
    a.GoalEnemy.EnemyPosition=new(0,0,2);
    a.GoalEnemy.KnownPlaces.LastSeenPlace.Position=a.GoalEnemy.EnemyPosition;
    foreach(var bot in new[]{a,b}) { group.Members.Add(bot.Id,bot); bot.EnemyController.KnownEnemies.Add(bot.GoalEnemy); }
    rooms.Map=new SiegeBuilding();
    rooms.Map.Exits.Add(new("one",new(-4,0,1)) {Visible=p=>p.x<0});
    rooms.Map.Exits.Add(new("two",new(4,0,-1)) {Visible=p=>p.x>0});
    a.GoalEnemy.Bot=a; b.GoalEnemy.Bot=b;
    return (group.Siege,a,b);
}
{
    var (action,a,b) = Setup();
    rooms.Map.Exits.Add(new("third",new(9,0,9)) {Visible=p=>false});
    int rolls = 0;
    action.GapRoll = () => { rolls++; return .7; };
    Check(!action.TryHold(a),"Rejected gap");
    Time.time = 2;
    Check(!action.TryHold(b) && rolls == 1,"Polling the same sighting cannot reroll a gap");
    Time.time = 19;
    action.GapRoll = () => .1;
    Check(action.TryHold(a) && action.TryHold(b) && log.Any(e=>e.Stage=="unwatched-exit"),"Two verified watchers on three exits");
}
{
    var (action,a,b)=Setup();
    var journal=world.TacticalJournal;
    Check(journal.Probes.Count==0,"No probe events when the file journal is quiet");
    journal.WritesActions=true;
    var c=new BotComponent("c") { Squad=a.Squad };
    a.Squad.SquadInfo.Members.Add(c.Id,c);
    c.GoalEnemy.EnemyProfileId="heard-only";
    c.GoalEnemy.KnownPlaces.LastSeenPlace=null;
    Check(!action.TryHold(c) && journal.Probes.Count==0,"Sound-only contact cannot start a map check");
    Check(action.TryHold(a) && action.TryHold(b),"Fresh sighting remains eligible in the same frame");
    Check(journal.Probes.Single()==("mapped","contact",2f),"Count one mapped opportunity, not two watchers");
    journal.Probes.Clear();
    journal.WritesActions=false;
}
{
    var (action,a,b)=Setup();
    var journal=world.TacticalJournal;
    journal.WritesActions=true;
    rooms.Map=null;
    Check(!action.TryHold(a) && !action.TryHold(b) && journal.Probes.Count==1,"One geometry query per squad per second");
    Time.time=1.1f;
    Check(!action.TryHold(a) && journal.Probes.Count==2 && log.Count==1,"Repeated probe and throttled refusal are distinct");
    Time.time=2.2f;
    b.GoalEnemy.EnemyProfileId="new-target";
    Check(!action.TryHold(b) && log.Count==2 && log[^1].Target=="new-target","Refusals distinguish new contacts");
    journal.WritesActions=false;
    journal.Probes.Clear();
}
foreach (Action<BotComponent> exclude in new Action<BotComponent>[] {
    b=>b.IsDead=true, b=>b.BotActive=false, b=>b.SAINLayersActive=false, b=>b.Supported=false,
    b=>b.Allowed=false, b=>b.Player.Environment=EFT.EnvironmentType.Indoor, b=>b.BotOwner.Memory.IsUnderFire=true,
    b=>b.DoorTactic.Active=true, b=>b.Decision.CurrentSelfDecision=ESelfActionType.FirstAid,
    b=>b.Grenade.GrenadeDangerPoint=new(), b=>b.GoalEnemy.IsVisible=true })
{
    var (action,a,b)=Setup(); exclude(b);
    Check(!action.TryHold(a) && log.Any(e=>e.Stage=="too-few-watchers"),"unavailable companion cannot cover an exit");
}
{
    var (action,a,b)=Setup();
    a.GoalEnemy.KnownPlaces.LastSeenPlace.TimeSincePositionUpdated=20;
    b.GoalEnemy.KnownPlaces.LastSeenPlace.TimeSincePositionUpdated=20;
    Check(!action.TryHold(a),"expired firsthand information");
    b.GoalEnemy.KnownPlaces.LastSquadSeenPlace=new() {TimeSincePositionUpdated=3,Position=new(0,0,1)};
    Time.time=2;
    Check(action.TryHold(a),"recent shared sighting restores planning");
}
foreach (string refusal in new[]{"unresolved-exit-door","too-few-watchers","incomplete-exit-coverage"})
{
    var (action,a,b)=Setup();
    if(refusal=="unresolved-exit-door") rooms.Map=null;
    if(refusal=="too-few-watchers") b.Memory.Location.IsIndoors=true;
    if(refusal=="incomplete-exit-coverage") rooms.Map.Exits[1].Visible=_=>false;
    Check(!action.TryHold(a) && log.Count==1 && log[0].Stage==refusal,"incorrect refusal "+refusal);
    Check(!action.Watch(a,out _) && action.Display(a)==null,"no action after refusal");
}
foreach (string cause in new[]{"covered","disabled","coverage-lost","moved","lost-contact","expired","other-room","interrupted"})
{
    var (action,a,b)=Setup();
    var mapped=rooms.Map;
    Check(action.TryHold(a) && action.TryHold(b),"entire squad assigned");
    Check(log.Count==2 && log.All(e=>e.Stage=="assigned") && log.Select(e=>e.Exit).Distinct().Count()==2,"distinct assignments");
    Check(action.Display(a)==null && action.Display(b)==null,"assignment alone cannot display watching");
    foreach(var bot in new[]{a,b})
    {
        bot.BotActivation.CurrentAction=new SiegeWatchAction(new(bot));
        Check(action.Watch(bot,out var exit) && Math.Sign(exit.x)==Math.Sign(bot.Position.x),"watch assigned exit");
        Check(action.Display(bot)=="SAIN:Action:Squad siege:Watching exit","native watcher caption");
        action.Watch(bot,out _);
    }
    Check(log.Count(e=>e.Stage=="watching")==2,"only one start for each participant");
    Time.time=.6f;
    switch(cause)
    {
        case "covered": Check(action.TryHold(a) && action.TryHold(b),"both still watching"); continue;
        case "disabled": SAINPlugin.LoadedPreset.GlobalSettings.General.WatchBuildingExits=false; break;
        case "coverage-lost": mapped.Exits[0].Resolved=false; break;
        case "moved": b.Position+=new Vector3(2,0,0); break;
        case "lost-contact": a.GoalEnemy.KnownPlaces.LastSeenPlace=b.GoalEnemy.KnownPlaces.LastSeenPlace=null; break;
        case "expired": Time.time=180; break;
        case "other-room": rooms.Map=new(); break;
        case "interrupted": action.Stopped(b); break;
    }
    if(cause!="interrupted") Check(!action.TryHold(a),"release on "+cause);
    Check(!action.Watch(a,out _) && !action.Watch(b,out _) && action.Display(a)==null && action.Display(b)==null,"both released on "+cause);
    string expected=cause switch { "moved"=>"coverage-lost","lost-contact" or "other-room"=>"contact-lost",
                                    "expired"=>"watch-expired","interrupted"=>"watch-interrupted",_=>cause };
    Check(log.Count(e=>e.Stage==expected)==2,"release receipts for "+cause);
}
{
    foreach (string scenario in new[] { "brake", "running", "stationary", "late", "floor", "too far", "blind" })
    {
        var (posts,runner,partner) = Setup();
        if (scenario != "stationary") runner.Player.Velocity = new(0,0,5);
        Check(posts.TryHold(runner), "take post "+scenario);
        Check(runner.Mover.Brakes == (scenario == "stationary" ? 0 : 1)
            && runner.Mover.TargetMoveSpeed == .65f, "stop the old route before the layer takes control "+scenario);
        var watch = new SiegeWatchAction(new(runner));
        Time.time = .25f;
        watch.Start();
        Time.time = scenario == "late" ? .76f : .38f;
        if (scenario != "running") runner.Player.Velocity = default;
        runner.Position += new Vector3(0,scenario == "floor" ? .6f : 0,scenario == "too far" ? 1.6f : 1.14f);
        watch.Update(null);
        if (scenario == "blind") rooms.Map.Exits[0].Visible = _ => false;
        Time.time = scenario == "late" ? .78f : .55f;
        Check(posts.TryHold(partner) == (scenario == "brake"), "only a stopped runner with coverage can settle "+scenario);
        if (scenario == "brake")
        {
            runner.Position += new Vector3(0,0,1.01f);
            watch.Update(null);
            Time.time = 1.1f;
            Check(!posts.TryHold(partner), "one metre of subsequent drift breaks the watch");
        }
    }
}
{
    foreach (bool stops in new[] { true, false })
    {
        var (posts,runner,partner) = Setup();
        runner.Player.Velocity = new(0,0,4);
        Check(posts.TryHold(runner), "take a running post");
        var watch = new SiegeWatchAction(new(runner));
        watch.Start();
        runner.Position += new Vector3(0,0,1.04f);
        runner.Player.Velocity = new(0,0,.4f);
        Time.time = .51f;
        Check(posts.TryHold(partner), "still braking at first squad check");
        Time.time = .58f;
        if (stops) runner.Player.Velocity = default;
        watch.Update(null);
        Time.time = 1.05f;
        Check(posts.TryHold(partner) == stops, "a guard must actually stop before the grace period expires");
    }
}
{
    var (siege,a,_) = Setup();
    var guard = new SiegeWatchAction(new(a));
    guard.Start();
    Check(a.Mover.Brakes == 0, "an unassigned watcher cannot stop the previous route");
    guard.Stop();
    Check(siege.TryHold(a), "post granted");
    guard.Start();
    guard.Update(null);
    guard.OnSteeringTicked();
    Check(a.Mover.Brakes == 1 && a.Mover.TargetMoveSpeed == 0f, "brake once on a live assignment");
    guard.Stop();
    Check(a.Mover.TargetMoveSpeed == .65f, "restore the previous pace on handoff");
    guard.Start();
    a.Mover.SetTargetMoveSpeed(.9f);
    guard.Stop();
    Check(a.Mover.Brakes == 2 && a.Mover.TargetMoveSpeed == .9f, "restart safely and preserve the next action's speed");
    a.Decision.CurrentSquadDecision=ESquadDecision.None;
    guard.Start();
    Check(a.Mover.Brakes == 2, "stale assignments cannot brake a different decision");
    guard.Stop();
}
{
    var (action,a,b)=Setup();
    Check(action.TryHold(a) && action.Watch(a,out _) && action.Watch(b,out _), "start both watches before layer reset");
    action.Stopped(a, sameDecision:true);
    Time.time=.2f;
    Check(action.Display(a)==null && action.TryHold(b) && action.Watch(a,out _), "allow a native action restart");
    Time.time=.8f;
    Check(action.TryHold(a) && action.TryHold(b), "a resumed watcher keeps the other assignment");
    action.Stopped(b, sameDecision:true);
    Time.time=1.4f;
    Check(!action.TryHold(a) && !action.Watch(a,out _), "an abandoned restart must release both members");
}
foreach (var (leader, limit) in new (EPersonality,float)[] {
    (EPersonality.Chad,60), (EPersonality.Wreckless,60), (EPersonality.GigaChad,60),
    (EPersonality.Normal,180), (EPersonality.Custom1,180),
    (EPersonality.Rat,300), (EPersonality.Coward,300), (EPersonality.Timmy,300), (EPersonality.SnappingTurtle,300) })
{
    var (action,a,b) = Setup();
    a.Info.Personality=leader;
    rooms.Map.Exits.Add(new("third",new(9,0,9)) {Visible=p=>false});
    int rolls = 0;
    action.GapRoll = () => { rolls++; return .1; };
    Check(action.TryHold(a) && action.TryHold(b), "admit a single gap");
    Check(!action.RetainsContact(a,"contact",0),"assignment alone cannot preserve a contact");
    Check(action.Watch(a,out _) && action.Watch(b,out _), "start both watchers");
    foreach (float t in new[]{15.1f, 35f, limit-.1f})
    {
        Time.time=t;
        a.GoalEnemy.KnownPlaces.LastSeenPlace.TimeSincePositionUpdated=t;
        b.GoalEnemy.KnownPlaces.LastSeenPlace.TimeSincePositionUpdated=t;
        Check(action.RetainsContact(a,"contact",t) && action.RetainsContact(b,"contact",t), "keep the assigned contact during silence");
        Check(!action.RetainsContact(a,"other",t) && !action.RetainsContact(new BotComponent("c"),"contact",t), "local memory only");
        Check(action.TryHold(a) && action.TryHold(b) && rolls==1,"continuous watch without new sightings or another roll");
    }
    Time.time=limit;
    Check(!action.RetainsContact(a,"contact",limit) && !action.TryHold(b) && log.Count(e=>e.Stage=="watch-expired")==2, leader+" fixed timeout");
    Check(!action.Watch(a,out _) && !action.RetainsContact(b,"contact",limit), "expiration releases the whole team");
}
{
    var (action,a,b) = Setup();
    Check(action.TryHold(a) && action.Watch(a,out _) && action.Watch(b,out _),"watch before danger");
    Time.time=45;
    b.BotOwner.Memory.IsUnderFire=true;
    Check(!action.TryHold(a) && !action.RetainsContact(b,"contact",45),"danger releases both watchers early");
}
foreach (string cause in new[]{"expired","target gone","lost coverage","different contact","inactive watch","visited"})
{
    var (action,a,b)=Setup();
    var contact=a.GoalEnemy;
    var checker=new EnemyKnownChecker(new(){ Enemy=contact });
    Check(action.TryHold(a) && action.Watch(a,out _) && action.Watch(b,out _),"watch owns the contact");
    Time.time=90;
    contact.KnownPlaces.LastSeenPlace.TimeSincePositionUpdated=Time.time;
    b.GoalEnemy.KnownPlaces.LastSeenPlace.TimeSincePositionUpdated=Time.time;
    checker.TickEnemy(Time.time,25,false);
    Check(contact.EnemyKnown && contact.KnownPlaces.TimeLastKnownUpdated==0,"wait beyond normal memory without inventing evidence");
    switch(cause)
    {
        case "expired": Time.time=180; break;
        case "target gone": contact.Active=false; break;
        case "lost coverage": b.Position+=new Vector3(3,0,0); action.TryHold(a); break;
        case "different contact": a.GoalEnemy=new() {EnemyProfileId="other",Bot=a}; break;
        case "inactive watch": action.Stopped(a); break;
        case "visited":
            checker.ReleaseSearch=true;
            checker.TickEnemy(Time.time,200,false);
            Check(contact.EnemyKnown && checker.LastSearchRelease==null,"ordinary search cannot evict an active watch");
            action.Stopped(b);
            break;
    }
    checker.TickEnemy(Time.time,cause=="visited" ? 200 : 25,false);
    Check(!contact.EnemyKnown, "no retained contact after "+cause);
}
Console.WriteLine($"{checks} room watch lifecycle checks passed.");
{
    var (action,a,b)=Setup();
    Check(action.TryHold(a) && action.Watch(b,out _),"watch started");
    Time.time=4;
    action.Stopped(b);
    Time.time=5.1f;
    a.GoalEnemy.KnownPlaces.LastSeenPlace.TimeSincePositionUpdated=2;
    b.GoalEnemy.KnownPlaces.LastSeenPlace.TimeSincePositionUpdated=2;
    Check(!action.TryHold(a),"an observation made during the interrupted watch cannot re-arm it");
    Time.time=6.2f;
    b.GoalEnemy.KnownPlaces.LastSeenPlace.TimeSincePositionUpdated=.1f;
    Check(action.TryHold(a),"a fresh sighting after release allows a new watch");
    Console.WriteLine("3 interrupted-watch observation checks passed.");
}

{
    var (_, observer, _) = Setup();
    var contact = observer.GoalEnemy;
    var checker = new EnemyKnownChecker(new() { Enemy = contact });
    for (int pass = 1; pass <= 2; pass++)
    {
        contact.Active = true;
        checker.TickEnemy(1, 25, false);
        Check(contact.EnemyKnown, "acquire ordinary contact");
        contact.Active = false;
        for (int frame = 0; frame < 250; frame++) checker.TickEnemy(2, 25, false);
        Check(!contact.EnemyKnown && checker.WatchResets == pass, "reset once per contact loss");
    }
}
