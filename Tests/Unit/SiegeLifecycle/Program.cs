using SAIN;
using SAIN.Components;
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
    return (new(),a,b);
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
        bot.BotActivation.CurrentAction=new SiegeWatchAction();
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
        case "expired": Time.time=61; break;
        case "other-room": rooms.Map=new(); break;
        case "interrupted": action.Stopped(b); break;
    }
    if(cause!="interrupted") Check(!action.TryHold(a),"release on "+cause);
    Check(!action.Watch(a,out _) && !action.Watch(b,out _) && action.Display(a)==null && action.Display(b)==null,"both released on "+cause);
    string expected=cause switch { "moved"=>"coverage-lost","lost-contact" or "other-room"=>"contact-lost",
                                    "expired"=>"watch-expired","interrupted"=>"watch-interrupted",_=>cause };
    Check(log.Count(e=>e.Stage==expected)==2,"release receipts for "+cause);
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
