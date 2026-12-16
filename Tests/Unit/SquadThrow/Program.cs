using EFT;
using EFT.InventoryLogic;
using SAIN;
using SAIN.Components;
using SAIN.Layers.Combat.Solo;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.SquadPlay;
using UnityEngine;

int checks=0;
void Check(bool ok,string description)
{
    if (!ok) throw new Exception(description);
    checks++;
}
var config=SAINPlugin.LoadedPreset.GlobalSettings.General;
var log=GameWorldComponent.Instance.TacticalJournal.Entries;
var item=new ThrowWeap("fixture-item");
(SquadThrow action,BotComponent actor,BotComponent mate) Setup()
{
    Time.time=0; config.CoordinateSquadThrow=true; log.Clear();
    var actor=new BotComponent("a"); var mate=new BotComponent("b") {Squad=actor.Squad};
    foreach(var bot in new[]{actor,mate})
    {
        actor.Squad.Members.Add(bot.ProfileId,bot);
        bot.EnemyController.Enemies.Add("DEV",bot.GoalEnemy);
    }
    mate.GoalEnemy.Status.ShotMeRecently=true;
    return (new SquadThrow(),actor,mate);
}
foreach (Action<BotComponent,BotComponent> decline in new Action<BotComponent,BotComponent>[] {
    (a,b)=>a.GoalEnemy.IsAI=true, (a,b)=>a.GoalEnemy.IsVisible=true, (a,b)=>a.GoalEnemy.InLineOfSight=true,
    (a,b)=>config.CoordinateSquadThrow=false, (a,b)=>b.GoalEnemy.Status.ShotMeRecently=false,
    (a,b)=>b.IsDead=true, (a,b)=>b.Supported=false, (a,b)=>b.Allowed=false,
    (a,b)=>b.Decision.CurrentSelfDecision=ESelfActionType.FirstAid, (a,b)=>b.Medical.ProtectPosture=true,
    (a,b)=>b.DoorTactic.Active=true, (a,b)=>b.Grenade.GrenadeDangerPoint=new(), (a,b)=>b.Position=new(36,0,0),
    (a,b)=>b.GoalEnemy.EnemyKnown=false, (a,b)=>b.GoalEnemy=new("other") })
{
    var (action,actor,mate)=Setup(); decline(actor,mate);
    action.OnNativeRequest(actor,item);
    Check(log.Count==0 && !action.ShouldHold(mate),"ineligible coordination request");
}
foreach (var outcome in new[]{"covered","never-held","action-changed","other-target","group-changed","disabled","expired"})
{
    var (action,actor,mate)=Setup();
    action.OnNativeRequest(actor,item);
    Check(action.ShouldHold(mate) && !action.ShouldHold(actor),"only the partner can hold");
    Check(log.Count==1 && action.Display(mate)==null,"request alone cannot confirm the action");
    if (outcome!="never-held")
    {
        mate.BotActivation.CurrentAction=new FreezeAction();
        mate.Decision.CurrentSquadDecision=ESquadDecision.CoverSquadThrow;
        action.Holding(mate); action.Holding(mate);
        Check(log.Count==2 && action.Display(mate)?.EndsWith("Holding angle")==true,"actual hold logged once");
    }
    if (outcome=="action-changed") mate.BotActivation.CurrentAction=null;
    if (outcome=="other-target") mate.EnemyController.Enemies.Add("other",new("other") { IsVisible=true });
    if (outcome=="group-changed") mate.Squad=new Squad();
    if (outcome=="disabled") config.CoordinateSquadThrow=false;
    if (outcome=="expired") Time.time=9;
    int before=log.Count;
    action.Released(actor,new Grenade("other",item));
    action.Released(actor,new Grenade("a",new("different-item")));
    Check(log.Count==before,"foreign objects do not acknowledge this request");
    actor.BotOwner.WeaponManager.Grenades.ThrowindNow=false;
    action.Released(actor,new Grenade("a",item));
    Check(outcome=="expired" ? log.Count==before : log.Count==before+1 && log[^1]==
        new Entry("a",outcome=="covered"?"released-with-holder":"released",item.Id,"DEV"),"incorrect receipt for "+outcome);
    action.Released(actor,new Grenade("a",item));
    Check(!action.ShouldHold(mate) && log.Count<=before+1,"release is idempotent");
}
Console.WriteLine($"{checks} coordinated action and receipt checks passed.");
