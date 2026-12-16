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
    private Vector3? _lastContact;
    private readonly AfterContactWindow _recovery = new();
    private float _lastFight = -1000f;
    private float _nextSample;
    private float _nextAction;
    private float _retryMove;
    private bool _triedReload;
    private string _phase;
    private string _feature;
    private BotComponent _supporting;
    private readonly TeammateCoverClaim _patientClaim = new();
    private BotComponent _protectedMate;
    private float _supportStarted;
    private float _supportRetry;
    private float _nextMedicalAttempt;
    private string _combatSupport;
    internal Vector3? CombatSupportLook { get; private set; }

    internal Vector3? TreatmentContact
    {
        get { return _feature == "H04" && Time.time - _lastFight < 60f ? _lastContact : null; }
    }

    internal string DisplayAction
    {
        get
        {
            return _combatSupport != null && Time.time <= _nextMateCheck + .25f || _feature == "S04" && _supporting != null
                    ? "SAIN:Action:Squad support:Covering teammate"
                : _feature == "H04"
                    ? _phase switch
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

    private float _nextMateCheck;
    private NavMeshPath _route;
    private CoverPoint _routeCover;

    internal CoverPoint TreatmentCover(NavMeshPath path)
    {
        return _route != null && ReferenceEquals(_route, path) ? _routeCover : null;
    }

    private Vector3 _routeTarget;
    private bool _triedCover;
    private CoverPoint _lastCombatCover;

    // Sample even while native combat owns the brain. BigBrain can skip evaluating lower layers.
    internal void Sample(BotComponent bot)
    {
        if (Time.time < _nextSample)
        {
            return;
        }
        _nextSample = Time.time + .25f;
        if (_combatSupport != null && Time.time > _nextMateCheck + .3f)
        {
            EndCombatSupport(bot);
        }
        if (bot.Decision.EnemyDecisions.HandedBack || !TacticalRoleScope.Supports(bot) || !TacticalIntegration.Allows(bot))
        {
            _lastContact = null;
            _lastCombatCover = null;
            _recovery.LeaveCombat();
            _recovery.Finish();
            _supporting = null;
            EndCombatSupport(bot);
            return;
        }
        var enemy = bot.GoalEnemy;
        if (bot.ActiveLayer == ESAINLayer.Combat)
        {
            if (Time.time - _lastFight >= 60f)
            {
                _lastContact = null;
                _lastCombatCover = null;
            }
            var cover = bot.Cover.CoverInUse ?? bot.Cover.CoverPoint_MovingTo;
            if (cover != null)
            {
                _lastCombatCover = cover;
            }
            else if (_lastCombatCover == null && bot.Cover.CoverPoints.Count > 0)
            {
                _lastCombatCover = bot.Cover.CoverPoints[0];
            }
            _recovery.ObserveCombat(Time.time);
            _lastFight = Time.time;
            if (enemy?.LastKnownPosition is { } known)
            {
                _lastContact = known;
            }
            _triedReload = false;
        }
        else
        {
            _recovery.LeaveCombat();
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
        if (Time.time < _supportRetry)
        {
            return null;
        }
        if (_protectedMate != null && Time.time - _supportStarted > 12f)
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
                || !mate.AfterContact._patientClaim.Available(bot.ProfileId, Time.time)
            )
            {
                continue;
            }
            if (mate == _protectedMate)
            {
                return mate;
            }
            candidate ??= mate;
        }
        if (_protectedMate == null)
        {
            return candidate;
        }
        Protect(bot, null);
        return null;
    }

    private void Protect(BotComponent bot, BotComponent mate)
    {
        if (_protectedMate != mate)
        {
            if (_protectedMate != null)
            {
                _protectedMate.AfterContact._patientClaim.Release(bot.ProfileId);
                _supportRetry = Time.time + 4f;
            }
            if (mate != null)
            {
                _supportStarted = Time.time;
            }
        }
        _protectedMate = mate;
        mate?.AfterContact._patientClaim.Take(bot.ProfileId, Time.time);
    }

    private void EndCombatSupport(BotComponent bot)
    {
        if (_combatSupport == null)
        {
            return;
        }
        _combatSupport = null;
        CombatSupportLook = null;
        Protect(bot, null);
        bot.OnTacticalManeuver("S04", "released");
    }

    internal bool CoverMateInCombat(BotComponent bot)
    {
        if (Time.time < _nextMateCheck)
        {
            return _combatSupport != null;
        }
        _nextMateCheck = Time.time + .2f;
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
        if (_combatSupport != mate.ProfileId)
        {
            bot.OnTacticalManeuver("S04", "covering " + mate.ProfileId);
        }
        _combatSupport = mate.ProfileId;
        return true;
    }

    internal bool Available(BotComponent bot)
    {
        if (
            bot.Decision.EnemyDecisions.HandedBack
            || !_lastContact.HasValue
            || Time.time - _lastFight >= 60f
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
        _supporting = null;
        if (cfg.CoverBusySquadmate && !Busy(bot) && bot.Cover.CoverInUse?.BotInThisCover == true)
        {
            _supporting = FindPatient(bot);
        }
        return _supporting != null || cfg.RecoverAfterContact && _recovery.Available(Time.time, MedicalWork(bot), Heard(bot));
    }

    private bool MedicalWork(BotComponent bot)
    {
        return bot.BotOwner.Medecine.Using
            || bot.Player.HandsController is IMedsController
            || bot.BotOwner.Medecine.FirstAid?.Have2Do == true
            || bot.BotOwner.Medecine.SurgicalKit?.HaveWork == true
            || FractureWork(bot);
    }

    private float _nextFractureCheck;
    private bool _treatableFracture;

    private bool FractureWork(BotComponent bot)
    {
        if (Time.time >= _nextFractureCheck)
        {
            _nextFractureCheck = Time.time + .5f;
            _treatableFracture = bot.Decision.SelfActionDecisions.HasFractureTreatment();
        }
        return _treatableFracture;
    }

    private float _nextListen;
    private Vector3? _heardAt;
    private bool _approaching;

    private bool Heard(BotComponent bot)
    {
        if (Time.time >= _nextListen)
        {
            _nextListen = Time.time + .4f;
            _approaching = false;
            _heardAt = GameWorldComponent.Instance?.SAINBotController?.BotHearing?.RecoverySounds.Listen(bot, out _approaching);
            if (_approaching && _heardAt.HasValue && (_heardAt.Value - bot.Position).sqrMagnitude < 225f && bot.BotOwner.Medecine.Using)
            {
                bot.Medical.TryCancelHeal();
            }
        }
        return _heardAt.HasValue;
    }

    internal void Act(BotComponent bot)
    {
        if (_route != null && (bot.BotOwner.Medecine.Using || bot.Player.HandsController is IMedsController))
        {
            if (
                _routeCover == null
                || bot.BotOwner.Medecine.FirstAid?.Using != true
                || bot.Mover.FindTacticalRoute(_route) == null
                || _routeCover.Collider == null
                || _routeCover.CoverData.IsBad
                || _routeCover.Spotted
                || _routeCover.GetStraightDistanceStatus(_routeCover.GetDistance(bot.Position)) == CoverStatus.InCover
            )
            {
                StopRoute(bot);
            }
            Set(bot, "H04", "treating");
            return;
        }
        if (Time.time < _nextAction || !Available(bot))
        {
            return;
        }
        _nextAction = Time.time + .25f;
        LookPoint = _lastContact;
        if (_supporting != null)
        {
            Protect(bot, _supporting);
            StopRoute(bot);
            Set(bot, "S04", "covering " + _supporting.ProfileId);
            return;
        }
        if (_feature == "S04")
        {
            Protect(bot, null);
        }
        float distance = Vector3.Distance(bot.Position, _lastContact.Value);
        if (!_recovery.Started)
        {
            _recovery.Begin(
                Time.time,
                bot.Info.Personality.ToString(),
                distance,
                bot.Memory.Health.BadlyInjured || bot.Memory.Health.Dying,
                Random.value * 100f,
                Random.Range(3f, 6f)
            );
            _nextMedicalAttempt = 0f;
            _triedCover = false;
        }
        bool heard = Heard(bot);
        if (heard)
        {
            _recovery.Hear(Time.time);
            LookPoint = _heardAt;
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
            && !_triedReload
            && NeedsPostCombatReload(owner)
            && bot.Player.HandsController is Player.FirearmController ready
            && !ready.Blindfire
            && ready.CanStartReload()
            && !ready.IsHandsProcessing()
        )
        {
            _triedReload = true;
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
        var cover = bot.Cover.CoverInUse ?? bot.Cover.CoverPoint_MovingTo ?? (needsCare ? _lastCombatCover : null);
        bool usable =
            cover?.Collider != null && !cover.CoverData.IsBad && !cover.Spotted && !SeasonalCover.FoliageCoverCollider(cover.Collider);
        bool reached = usable && cover.GetStraightDistanceStatus(cover.GetDistance(bot.Position)) == CoverStatus.InCover;
        if ((needsCare || !_triedCover && Time.time - _lastFight < 14f) && usable && !reached && Move(bot, cover.Position, cover))
        {
            Set(bot, "H04", "moving to cover");
            if (needsCare && !_approaching && !reload.Reloading && Time.time >= _nextMedicalAttempt && bot.Cover.WalkingToMedicalCover())
            {
                _nextMedicalAttempt = Time.time + 1f;
                if (bot.SelfActions.TryStartFirstAid(_lastContact))
                {
                    Set(bot, "H04", "requested first aid");
                }
            }
            return;
        }
        if (!_triedCover && _phase == "moving to cover" && reached)
        {
            _recovery.RenewWatch(Time.time, Random.Range(3f, 6f));
        }
        _triedCover = true;
        if (!_approaching && !reload.Reloading && Time.time >= _nextMedicalAttempt && needsCare)
        {
            _nextMedicalAttempt = Time.time + 1f;
            if (bot.SelfActions.TryStartFirstAid(_lastContact))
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
        if (!_recovery.Watching(Time.time))
        {
            if (!needsCare && _recovery.Inspect && distance > 3f && Move(bot, _lastContact.Value))
            {
                Set(bot, "H04", "inspecting last contact");
                return;
            }
            // A refused kit is not treatment. Hand back to patrol when the ordinary watch
            // expires so the next layer can find another route and retry care.
            _recovery.Finish();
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
        if (_route != null && (target - _routeTarget).sqrMagnitude < 1f && bot.Mover.FindTacticalRoute(_route) != null)
        {
            _routeCover = destinationCover;
            return true;
        }
        bool sameTarget = (target - _routeTarget).sqrMagnitude < 1f;
        if (sameTarget && Time.time < _retryMove)
        {
            return false;
        }
        StopRoute(bot);
        _routeTarget = target;
        _retryMove = Time.time + 1f;
        if (!bot.Mover.CanGoToPoint(target, out var path) || !bot.Mover.WalkToPointByWay(path))
        {
            return false;
        }
        _route = path;
        _routeCover = destinationCover;
        return true;
    }

    private void Set(BotComponent bot, string id, string next)
    {
        if (_phase == next && _feature == id)
        {
            return;
        }
        if (_feature != null && _feature != id)
        {
            bot.OnTacticalManeuver(_feature, "released");
        }
        _feature = id;
        _phase = next;
        bot.DiagnosticJournal?.Detail(
            bot,
            id,
            next,
            new
            {
                secondsSinceFight = Time.time - _lastFight,
                triedCover = _triedCover,
                triedReload = _triedReload,
                support = _supporting?.ProfileId,
                routeActive = _route != null,
            }
        );
        bot.OnTacticalManeuver(id, next);
    }

    private void StopRoute(BotComponent bot)
    {
        if (_route != null)
        {
            bot.Mover.CancelTacticalRoute(_route);
        }
        _route = null;
        _routeCover = null;
    }

    internal void Release(BotComponent bot)
    {
        if (_recovery.Started)
        {
            _recovery.Finish();
        }
        StopRoute(bot);
        if (_combatSupport == null)
        {
            Protect(bot, null);
        }
        if (_feature != null)
        {
            bot.OnTacticalManeuver(_feature, "released");
        }
        _feature = _phase = null;
        LookPoint = null;
        _supporting = null;
    }
}
