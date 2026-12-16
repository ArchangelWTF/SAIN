using DrakiaXYZ.BigBrain.Brains;
using EFT;
using SAIN.Components;
using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes;
using SAIN.SAINComponent.Classes.Decision;
using SAIN.SAINComponent.Classes.WeaponFunction;
using SAIN.SAINComponent.SubComponents.CoverFinder;
using UnityEngine;
using UnityEngine.AI;

namespace SAIN.Layers;

// Below the native combat and self-action layers, above normal patrol and looting.
public sealed class AfterContactLayer(BotOwner owner, int priority) : SAINLayer(owner, priority, Name, ESAINLayer.Squad)
{
    public static readonly string Name = BuildLayerName("After contact");

    public override bool IsActive()
    {
        bool active = GetBotComponent() && Bot.AfterContact.Available(Bot);
        CheckActiveChanged(active);
        return active;
    }

    public override Action GetNextAction()
    {
        return new(typeof(AfterContactAction), "Recover and watch");
    }

    public override bool IsCurrentActionEnding()
    {
        return false;
    }
}

public sealed class AfterContactAction(BotOwner owner) : BotAction(owner, nameof(AfterContactAction))
{
    public override void Update(CustomLayer.ActionData data)
    {
        Bot.AfterContact.Act(Bot);
    }

    public override void OnSteeringTicked()
    {
        if (TryShootAnyTarget(Bot.GoalEnemy))
        {
            return;
        }
        if (Bot.AfterContact.LookPoint.HasValue)
        {
            Bot.Steering.LookToPoint(Bot.AfterContact.LookPoint.Value);
        }
        else
        {
            Bot.Steering.SteerByPriority(Bot.GoalEnemy);
        }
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
    private readonly AfterContactWindow recovery = new();
    private float lastFight = -1000f;
    private float nextSample;
    private float nextAction;
    private float retryMove;
    private bool triedReload;
    private string phase;
    private string feature;
    private BotComponent supporting;
    private readonly TeammateCoverClaim patientClaim = new();
    private BotComponent protectedMate;
    private float supportStarted;
    private float supportRetry;
    private float nextMedicalAttempt;
    private string combatSupport;
    internal Vector3? CombatSupportLook { get; private set; }

    internal Vector3? TreatmentContact
    {
        get { return feature == "H04" && Time.time - lastFight < 60f ? lastContact : null; }
    }

    internal string DisplayAction
    {
        get
        {
            return combatSupport != null && Time.time <= nextMateCheck + .25f || feature == "S04" && supporting != null
                    ? "SAIN:Action:Squad support:Covering teammate"
                : feature == "H04"
                    ? phase switch
                    {
                        "treating" => "SAIN:Action:After combat:Treating injury",
                        "reloading" => "SAIN:Action:After combat:Reloading",
                        "moving to cover" => "SAIN:Action:After combat:Moving to cover",
                        "requested first aid" => "SAIN:Action:After combat:Requested first aid",
                        "requested reload" => "SAIN:Action:After combat:Requested reload",
                        "regrouping" => "SAIN:Action:After combat:Regrouping",
                        "watching last contact" => "SAIN:Action:After combat:Watching last contact",
                        "inspecting last contact" => "SAIN:Action:After combat:Checking last known position",
                        _ => null,
                    }
                : null;
        }
    }

    private float nextMateCheck;
    private NavMeshPath route;
    private CoverPoint routeCover;

    internal CoverPoint TreatmentCover(NavMeshPath path)
    {
        return route != null && ReferenceEquals(route, path) ? routeCover : null;
    }

    private Vector3 routeTarget;
    private bool triedCover;
    private CoverPoint lastCombatCover;

    // Sample even while native combat owns the brain. BigBrain can skip evaluating lower layers.
    internal void Sample(BotComponent bot)
    {
        if (Time.time < nextSample)
        {
            return;
        }
        nextSample = Time.time + .25f;
        if (combatSupport != null && Time.time > nextMateCheck + .3f)
        {
            EndCombatSupport(bot);
        }
        if (bot.Decision.EnemyDecisions.HandedBack || !TacticalRoleScope.Supports(bot) || !TacticalIntegration.Allows(bot))
        {
            lastContact = null;
            lastCombatCover = null;
            recovery.LeaveCombat();
            recovery.Finish();
            supporting = null;
            EndCombatSupport(bot);
            return;
        }
        var enemy = bot.GoalEnemy;
        if (bot.ActiveLayer == ESAINLayer.Combat)
        {
            if (Time.time - lastFight >= 60f)
            {
                lastContact = null;
                lastCombatCover = null;
            }
            var cover = bot.Cover.CoverInUse ?? bot.Cover.CoverPoint_MovingTo;
            if (cover != null)
            {
                lastCombatCover = cover;
            }
            else if (lastCombatCover == null && bot.Cover.CoverPoints.Count > 0)
            {
                lastCombatCover = bot.Cover.CoverPoints[0];
            }
            recovery.ObserveCombat(Time.time);
            lastFight = Time.time;
            if (enemy?.LastKnownPosition is { } known)
            {
                lastContact = known;
            }
            triedReload = false;
        }
        else
        {
            recovery.LeaveCombat();
        }
    }

    private static bool Busy(BotComponent bot)
    {
        return bot.BotOwner.Medecine.Using
            || bot.Player.HandsController is IMedsController
            || bot.Player.HandsController is Player.FirearmController gun && gun.IsInReloadOperation();
    }

    private BotComponent FindPatient(BotComponent bot)
    {
        if (Time.time < supportRetry)
        {
            return null;
        }
        if (protectedMate != null && Time.time - supportStarted > 12f)
        {
            Protect(bot, null);
            return null;
        }
        BotComponent candidate = null;
        foreach (var mate in bot.Squad.VisibleMembers)
        {
            if (
                mate == null
                || mate == bot
                || mate.IsDead
                || (mate.Position - bot.Position).sqrMagnitude > 400f
                || !Busy(mate)
                || !mate.AfterContact.patientClaim.Available(bot.ProfileId, Time.time)
            )
            {
                continue;
            }
            if (mate == protectedMate)
            {
                return mate;
            }
            candidate ??= mate;
        }
        if (protectedMate == null)
        {
            return candidate;
        }
        Protect(bot, null);
        return null;
    }

    private void Protect(BotComponent bot, BotComponent mate)
    {
        if (protectedMate != mate)
        {
            if (protectedMate != null)
            {
                protectedMate.AfterContact.patientClaim.Release(bot.ProfileId);
                supportRetry = Time.time + 4f;
            }
            if (mate != null)
            {
                supportStarted = Time.time;
            }
        }
        protectedMate = mate;
        mate?.AfterContact.patientClaim.Take(bot.ProfileId, Time.time);
    }

    private void EndCombatSupport(BotComponent bot)
    {
        if (combatSupport == null)
        {
            return;
        }
        combatSupport = null;
        CombatSupportLook = null;
        Protect(bot, null);
        bot.OnTacticalManeuver("S04", "released");
    }

    internal bool CoverMateInCombat(BotComponent bot)
    {
        if (Time.time < nextMateCheck)
        {
            return combatSupport != null;
        }
        nextMateCheck = Time.time + .2f;
        BotComponent mate = null;
        if (
            SAINPlugin.LoadedPreset.GlobalSettings.General.CoverBusySquadmate
            && !Busy(bot)
            && bot.GoalEnemy is { IsVisible: false, LastKnownPosition: not null } enemy
            && enemy.TimeSinceLastKnownUpdated < 8f
            && !bot.BotOwner.Memory.IsUnderFire
            && !bot.Suppression.IsSuppressed
            && bot.Decision.CurrentSelfDecision == ESelfActionType.None
            && bot.Cover.CoverInUse?.BotInThisCover == true
        )
        {
            mate = FindPatient(bot);
        }
        if (mate == null)
        {
            EndCombatSupport(bot);
            return false;
        }
        Protect(bot, mate);
        CombatSupportLook = bot.GoalEnemy.LastKnownPosition;
        if (combatSupport != mate.ProfileId)
        {
            bot.OnTacticalManeuver("S04", "covering " + mate.ProfileId);
        }
        combatSupport = mate.ProfileId;
        return true;
    }

    internal bool Available(BotComponent bot)
    {
        if (
            bot.Decision.EnemyDecisions.HandedBack
            || !lastContact.HasValue
            || Time.time - lastFight >= 60f
            || bot.IsDead
            || !bot.BotActive
            || !TacticalIntegration.Allows(bot)
            || !TacticalRoleScope.Supports(bot)
            || bot.BotOwner.Memory.IsUnderFire
            || bot.GoalEnemy?.IsVisible == true
            || bot.BotOwner.DoorOpener.Interacting
            || bot.Decision.CurrentCombatDecision != ECombatDecision.None
            || bot.Decision.CurrentSquadDecision != ESquadDecision.None
            || bot.Decision.CurrentSelfDecision != ESelfActionType.None
        )
        {
            return false;
        }
        var cfg = SAINPlugin.LoadedPreset.GlobalSettings.General;
        supporting = null;
        if (cfg.CoverBusySquadmate && !Busy(bot) && bot.Cover.CoverInUse?.BotInThisCover == true)
        {
            supporting = FindPatient(bot);
        }
        return supporting != null || cfg.RecoverAfterContact && recovery.Available(Time.time, MedicalWork(bot), Heard(bot));
    }

    private bool MedicalWork(BotComponent bot)
    {
        return bot.BotOwner.Medecine.Using
            || bot.Player.HandsController is IMedsController
            || bot.BotOwner.Medecine.FirstAid?.Have2Do == true
            || bot.BotOwner.Medecine.SurgicalKit?.HaveWork == true
            || FractureWork(bot);
    }

    private float nextFractureCheck;
    private bool treatableFracture;

    private bool FractureWork(BotComponent bot)
    {
        if (Time.time >= nextFractureCheck)
        {
            nextFractureCheck = Time.time + .5f;
            treatableFracture = bot.Decision.SelfActionDecisions.HasFractureTreatment();
        }
        return treatableFracture;
    }

    private float nextListen;
    private Vector3? heardAt;
    private bool approaching;

    private bool Heard(BotComponent bot)
    {
        if (Time.time >= nextListen)
        {
            nextListen = Time.time + .4f;
            approaching = false;
            heardAt = GameWorldComponent.Instance?.SAINBotController?.BotHearing?.RecoverySounds.Listen(bot, out approaching);
            if (approaching && heardAt.HasValue && (heardAt.Value - bot.Position).sqrMagnitude < 225f && bot.BotOwner.Medecine.Using)
            {
                bot.Medical.TryCancelHeal();
            }
        }
        return heardAt.HasValue;
    }

    internal void Act(BotComponent bot)
    {
        if (route != null && (bot.BotOwner.Medecine.Using || bot.Player.HandsController is IMedsController))
        {
            if (
                routeCover == null
                || bot.BotOwner.Medecine.FirstAid?.Using != true
                || bot.Mover.FindTacticalRoute(route) == null
                || routeCover.Collider == null
                || routeCover.CoverData.IsBad
                || routeCover.Spotted
                || routeCover.GetStraightDistanceStatus(routeCover.GetDistance(bot.Position)) == CoverStatus.InCover
            )
            {
                StopRoute(bot);
            }
            Set(bot, "H04", "treating");
            return;
        }
        if (Time.time < nextAction || !Available(bot))
        {
            return;
        }
        nextAction = Time.time + .25f;
        LookPoint = lastContact;
        if (supporting != null)
        {
            Protect(bot, supporting);
            StopRoute(bot);
            Set(bot, "S04", "covering " + supporting.ProfileId);
            return;
        }
        if (feature == "S04")
        {
            Protect(bot, null);
        }
        float distance = Vector3.Distance(bot.Position, lastContact.Value);
        if (!recovery.Started)
        {
            recovery.Begin(
                Time.time,
                bot.Info.Personality.ToString(),
                distance,
                bot.Memory.Health.BadlyInjured || bot.Memory.Health.Dying,
                Random.value * 100f,
                Random.Range(3f, 6f)
            );
            nextMedicalAttempt = 0f;
            triedCover = false;
        }
        bool heard = Heard(bot);
        if (heard)
        {
            recovery.Hear(Time.time);
            LookPoint = heardAt;
        }
        var owner = bot.BotOwner;
        var reload = owner.WeaponManager.Reload;
        if (owner.Medecine.Using || bot.Player.HandsController is IMedsController)
        {
            StopRoute(bot);
            Set(bot, "H04", "treating");
            return;
        }
        bool inOperation = bot.Player.HandsController is Player.FirearmController hands && hands.IsInReloadOperation();
        if (
            !inOperation
            && !reload.Reloading
            && !triedReload
            && NeedsPostCombatReload(owner)
            && bot.Player.HandsController is Player.FirearmController ready
            && !ready.Blindfire
            && ready.CanStartReload()
            && !ready.IsHandsProcessing()
        )
        {
            triedReload = true;
            using var rifleCheck = new RifleReloadCheck(bot);
            if (
                reload.CanReload(true, out var magazine, out var rounds)
                && (magazine != null || rounds?.Count > 0 && ReloadMagazineGain.HasRoomForLooseAmmo(ready.Item))
            )
            {
                owner.ShootData.EndShoot();
                reload.Reloading = true;
                if (magazine != null)
                {
                    reload.ReloadMagazine(magazine);
                }
                else
                {
                    reload.ReloadAmmo(rounds);
                }
                Set(bot, "H04", "requested reload");
            }
        }
        if (bot.Player.HandsController is Player.FirearmController active && active.IsInReloadOperation())
        {
            StopRoute(bot);
            Set(bot, "H04", "reloading");
            return;
        }
        bool needsCare = MedicalWork(bot);
        var cover = bot.Cover.CoverInUse ?? bot.Cover.CoverPoint_MovingTo ?? (needsCare ? lastCombatCover : null);
        bool usable =
            cover?.Collider != null && !cover.CoverData.IsBad && !cover.Spotted && !SeasonalCover.FoliageCoverCollider(cover.Collider);
        bool reached = usable && cover.GetStraightDistanceStatus(cover.GetDistance(bot.Position)) == CoverStatus.InCover;
        if ((needsCare || !triedCover && Time.time - lastFight < 14f) && usable && !reached && Move(bot, cover.Position, cover))
        {
            Set(bot, "H04", "moving to cover");
            if (needsCare && !approaching && !reload.Reloading && Time.time >= nextMedicalAttempt && bot.Cover.WalkingToMedicalCover())
            {
                nextMedicalAttempt = Time.time + 1f;
                if (bot.SelfActions.TryStartFirstAid(lastContact))
                {
                    Set(bot, "H04", "requested first aid");
                }
            }
            return;
        }
        if (!triedCover && phase == "moving to cover" && reached)
        {
            recovery.RenewWatch(Time.time, Random.Range(3f, 6f));
        }
        triedCover = true;
        if (!approaching && !reload.Reloading && Time.time >= nextMedicalAttempt && needsCare)
        {
            nextMedicalAttempt = Time.time + 1f;
            if (bot.SelfActions.TryStartFirstAid(lastContact))
            {
                StopRoute(bot);
                Set(bot, "H04", "requested first aid");
                return;
            }
        }
        var leader = bot.Squad.LeaderComponent;
        if (
            !heard
            && leader != null
            && leader != bot
            && !leader.IsDead
            && AfterContactWindow.Regroup((leader.Position - bot.Position).sqrMagnitude)
            && Move(bot, leader.Position)
        )
        {
            Set(bot, "H04", "regrouping");
            return;
        }
        if (!recovery.Watching(Time.time))
        {
            if (!needsCare && recovery.Inspect && distance > 3f && Move(bot, lastContact.Value))
            {
                Set(bot, "H04", "inspecting last contact");
                return;
            }
            // A refused kit is not treatment. Hand back to patrol when the ordinary watch
            // expires so the next layer can find another route and retry care.
            recovery.Finish();
            StopRoute(bot);
            return;
        }
        StopRoute(bot);
        Set(bot, "H04", "watching last contact");
    }

    private static bool NeedsPostCombatReload(BotOwner owner)
    {
        SAINBotSuppressClass.CalcAmmoRatio(owner, out int loaded, out int capacity);
        return AfterContactWindow.Reload(loaded, capacity);
    }

    private bool Move(BotComponent bot, Vector3 target, CoverPoint destinationCover = null)
    {
        if (route != null && (target - routeTarget).sqrMagnitude < 1f && bot.Mover.FindTacticalRoute(route) != null)
        {
            routeCover = destinationCover;
            return true;
        }
        bool sameTarget = (target - routeTarget).sqrMagnitude < 1f;
        if (sameTarget && Time.time < retryMove)
        {
            return false;
        }
        StopRoute(bot);
        routeTarget = target;
        retryMove = Time.time + 1f;
        if (!bot.Mover.CanGoToPoint(target, out var path) || !bot.Mover.WalkToPointByWay(path))
        {
            return false;
        }
        route = path;
        routeCover = destinationCover;
        return true;
    }

    private void Set(BotComponent bot, string id, string next)
    {
        if (phase == next && feature == id)
        {
            return;
        }
        if (feature != null && feature != id)
        {
            bot.OnTacticalManeuver(feature, "released");
        }
        feature = id;
        phase = next;
        bot.DiagnosticJournal?.Detail(
            bot,
            id,
            next,
            new
            {
                secondsSinceFight = Time.time - lastFight,
                triedCover,
                triedReload,
                support = supporting?.ProfileId,
                routeActive = route != null,
            }
        );
        bot.OnTacticalManeuver(id, next);
    }

    private void StopRoute(BotComponent bot)
    {
        if (route != null)
        {
            bot.Mover.CancelTacticalRoute(route);
        }
        route = null;
        routeCover = null;
    }

    internal void Release(BotComponent bot)
    {
        if (recovery.Started)
        {
            recovery.Finish();
        }
        StopRoute(bot);
        if (combatSupport == null)
        {
            Protect(bot, null);
        }
        if (feature != null)
        {
            bot.OnTacticalManeuver(feature, "released");
        }
        feature = phase = null;
        LookPoint = null;
        supporting = null;
    }
}
