using DrakiaXYZ.BigBrain.Brains;
using EFT;
using SAIN.Components;
using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes;
using UnityEngine;
using UnityEngine.AI;

namespace SAIN.Layers;

// Below the native combat and self-action layers, above normal patrol and looting.
public sealed class AfterContactLayer(BotOwner owner, int priority)
    : SAINLayer(owner,priority,BuildLayerName("After contact"),ESAINLayer.Squad)
{
    public override bool IsActive()
    {
        bool active = GetBotComponent() && Bot.AfterContact.Available(Bot);
        CheckActiveChanged(active);
        return active;
    }

    public override Action GetNextAction() => new(typeof(AfterContactAction),"Recover and watch");
    public override bool IsCurrentActionEnding() => false;
}

public sealed class AfterContactAction(BotOwner owner) : BotAction(owner,nameof(AfterContactAction))
{
    public override void Update(CustomLayer.ActionData data) => Bot.AfterContact.Act(Bot);
    public override void OnSteeringTicked()
    {
        if (Bot.AfterContact.LookPoint.HasValue) Bot.Steering.LookToPoint(Bot.AfterContact.LookPoint.Value);
        else Bot.Steering.SteerByPriority(Bot.GoalEnemy);
    }
    public override void Stop()
    {
        Bot?.AfterContact.Release(Bot);
        base.Stop();
    }
}

internal sealed class AfterContactRecovery
{
    internal Vector3? LookPoint { get; private set; }
    private Vector3? lastContact;
    private float lastFight = -1000f, nextSample, nextAction, retryMove;
    private bool triedReload;
    private string phase, feature;
    private BotComponent supporting;
    private readonly TeammateCoverClaim patientClaim = new();
    private BotComponent protectedMate;
    private string combatSupport;
    internal Vector3? CombatSupportLook { get; private set; }
    internal string DisplayAction => combatSupport != null && Time.time <= nextMateCheck + .25f || feature == "S04" && supporting != null
        ? "SAIN:Action:Squad support:Covering teammate"
        : feature == "H04" ? phase switch
        {
            "treating" => "SAIN:Action:After combat:Treating injury",
            "reloading" => "SAIN:Action:After combat:Reloading",
            "moving to cover" => "SAIN:Action:After combat:Moving to cover",
            "requested first aid" => "SAIN:Action:After combat:Requested first aid",
            "requested reload" => "SAIN:Action:After combat:Requested reload",
            "regrouping" => "SAIN:Action:After combat:Regrouping",
            "watching last contact" => "SAIN:Action:After combat:Watching last contact",
            _ => null
        } : null;
    private float nextMateCheck;
    private NavMeshPath route;

    // Sample even while native combat owns the brain. BigBrain can skip evaluating lower layers.
    internal void Sample(BotComponent bot)
    {
        if (Time.time<nextSample) return;
        nextSample=Time.time+.25f;
        if (combatSupport!=null && Time.time>nextMateCheck+.3f) EndCombatSupport(bot);
        if (!TacticalRoleScope.Supports(bot) || !TacticalIntegration.Allows(bot))
        {
            lastContact=null;
            supporting=null;
            EndCombatSupport(bot);
            return;
        }
        var enemy=bot.GoalEnemy;
        if (enemy?.LastKnownPosition is { } known && (enemy.IsVisible || bot.BotOwner.Memory.IsUnderFire ||
            enemy.Seen && enemy.TimeSinceSeen<2f))
        {
            lastFight=Time.time;
            lastContact=known;
            triedReload=false;
        }
    }

    private static bool Busy(BotComponent bot) => bot.BotOwner.Medecine.Using || bot.Player.HandsController is IMedsController ||
        bot.Player.HandsController is Player.FirearmController gun && gun.IsInReloadOperation();

    private BotComponent FindPatient(BotComponent bot)
    {
        foreach (var mate in bot.Squad.VisibleMembers)
            if (mate!=null && mate!=bot && !mate.IsDead && (mate.Position-bot.Position).sqrMagnitude<=400f &&
                Busy(mate) && mate.AfterContact.patientClaim.Available(bot.ProfileId,Time.time))
                return mate;
        return null;
    }

    private void Protect(BotComponent bot,BotComponent mate)
    {
        if (protectedMate!=mate) protectedMate?.AfterContact.patientClaim.Release(bot.ProfileId);
        protectedMate=mate;
        mate?.AfterContact.patientClaim.Take(bot.ProfileId,Time.time);
    }

    private void EndCombatSupport(BotComponent bot)
    {
        if (combatSupport==null) return;
        combatSupport=null;
        CombatSupportLook=null;
        Protect(bot,null);
        bot.OnTacticalManeuver("S04","released");
    }

    internal bool CoverMateInCombat(BotComponent bot)
    {
        if (Time.time<nextMateCheck) return combatSupport!=null;
        nextMateCheck=Time.time+.2f;
        BotComponent mate=null;
        if (SAINPlugin.LoadedPreset.GlobalSettings.General.CoverBusySquadmate && !Busy(bot) &&
            bot.GoalEnemy is { IsVisible:false, LastKnownPosition: not null } enemy && enemy.TimeSinceLastKnownUpdated<8f &&
            !bot.BotOwner.Memory.IsUnderFire && !bot.Suppression.IsSuppressed &&
            bot.Decision.CurrentSelfDecision==ESelfActionType.None && bot.Cover.CoverInUse?.BotInThisCover==true)
            mate=FindPatient(bot);
        if (mate==null) { EndCombatSupport(bot); return false; }
        Protect(bot,mate);
        CombatSupportLook=bot.GoalEnemy.LastKnownPosition;
        if (combatSupport!=mate.ProfileId) bot.OnTacticalManeuver("S04","covering "+mate.ProfileId);
        combatSupport=mate.ProfileId;
        return true;
    }

    internal bool Available(BotComponent bot)
    {
        if (!lastContact.HasValue || Time.time-lastFight>35f || bot.IsDead || !bot.BotActive ||
            !TacticalIntegration.Allows(bot) || !TacticalRoleScope.Supports(bot) ||
            bot.BotOwner.Memory.IsUnderFire || bot.GoalEnemy?.IsVisible==true || bot.BotOwner.DoorOpener.Interacting ||
            bot.Decision.CurrentCombatDecision!=ECombatDecision.None || bot.Decision.CurrentSquadDecision!=ESquadDecision.None ||
            bot.Decision.CurrentSelfDecision!=ESelfActionType.None) return false;
        var cfg=SAINPlugin.LoadedPreset.GlobalSettings.General;
        supporting=null;
        if (cfg.CoverBusySquadmate && !Busy(bot) && bot.Cover.CoverInUse?.BotInThisCover==true)
            supporting=FindPatient(bot);
        return supporting!=null || cfg.RecoverAfterContact && Time.time-lastFight>=2f && Time.time-lastFight<=25f;
    }

    internal void Act(BotComponent bot)
    {
        if (Time.time<nextAction || !Available(bot)) return;
        nextAction=Time.time+.25f;
        LookPoint=lastContact;
        if (supporting!=null)
        {
            Protect(bot,supporting);
            StopRoute(bot);
            Set(bot,"S04","covering "+supporting.ProfileId);
            return;
        }
        if (feature=="S04") Protect(bot,null);
        var owner=bot.BotOwner;
        var reload=owner.WeaponManager.Reload;
        if (Busy(bot)) { StopRoute(bot); Set(bot,"H04",owner.Medecine.Using?"treating":"reloading"); return; }
        var cover=bot.Cover.CoverInUse ?? bot.Cover.CoverPoint_MovingTo;
        if (cover!=null && !cover.BotInThisCover && !cover.CoverData.IsBad && Move(bot,cover.Position))
        { Set(bot,"H04","moving to cover"); return; }
        if (bot.SelfActions.DoFirstAid())
        { StopRoute(bot); Set(bot,"H04","requested first aid"); return; }
        if (!triedReload && reload.MaxBulletCount>0 && reload.BulletCount<.6f*reload.MaxBulletCount)
        {
            triedReload=true;
            if (reload.CanReload(true,out var magazine,out var rounds) && (magazine!=null || rounds?.Count>0))
            {
                StopRoute(bot);
                owner.ShootData.EndShoot();
                reload.Reloading=true;
                if (magazine!=null) reload.ReloadMagazine(magazine); else reload.ReloadAmmo(rounds);
                Set(bot,"H04","requested reload");
                return;
            }
        }
        var leader=bot.Squad.LeaderComponent;
        if (Time.time-lastFight>12 && leader!=null && leader!=bot && !leader.IsDead &&
            (leader.Position-bot.Position).sqrMagnitude>144 && Move(bot,leader.Position))
        { Set(bot,"H04","regrouping"); return; }
        StopRoute(bot);
        Set(bot,"H04","watching last contact");
    }

    private bool Move(BotComponent bot,Vector3 target)
    {
        if (route!=null && bot.Mover.FindTacticalRoute(route)!=null) return true;
        if (Time.time<retryMove) return false;
        retryMove=Time.time+1f;
        if (!bot.Mover.CanGoToPoint(target,out var path) || !bot.Mover.WalkToPointByWay(path)) return false;
        route=path;
        return true;
    }

    private void Set(BotComponent bot,string id,string next)
    {
        if (phase==next && feature==id) return;
        if (feature!=null && feature!=id) bot.OnTacticalManeuver(feature,"released");
        feature=id;
        phase=next;
        bot.OnTacticalManeuver(id,next);
    }

    private void StopRoute(BotComponent bot)
    {
        if (route!=null) bot.Mover.CancelTacticalRoute(route);
        route=null;
    }

    internal void Release(BotComponent bot)
    {
        StopRoute(bot);
        if (combatSupport==null) Protect(bot,null);
        if (feature!=null) bot.OnTacticalManeuver(feature,"released");
        feature=phase=null;
        LookPoint=null;
        supporting=null;
    }
}
