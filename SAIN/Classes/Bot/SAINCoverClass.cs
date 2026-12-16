using System;
using System.Collections.Generic;
using EFT;
using EFT.Ballistics;
using SAIN.Components;
using SAIN.Components.CoverFinder;
using SAIN.Helpers;
using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.GlobalSettings;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.SubComponents.CoverFinder;
using UnityEngine;

namespace SAIN.SAINComponent.Classes;

public enum CoverFinderState
{
    off = 0,
    on = 1,
}

public enum ECoverSeekingState
{
    None,
    NoCover,
    MoveTo,
    Shift,
    HoldInCover,
}

public partial class SAINCoverClass : BotComponentClassBase
{
    public ECoverSeekingState CoverSeekingState { get; private set; }

    public event Action OnSpottedInCover;

    public CoverPoint CoverInUse { get; private set; }

    private float _spottedTime;

    public bool SpottedInCover
    {
        get { return _spottedTime > Time.time; }
    }

    public bool HasCover
    {
        get { return CoverInUse != null; }
    }

    public CoverFinderState CurrentCoverFinderState { get; private set; }

    public List<CoverPoint> CoverPoints
    {
        get { return CoverFinder.CoverPoints; }
    }

    public CoverFinderComponent CoverFinder { get; }
    public float LastHitInCoverTime { get; private set; }

    public float TimeSinceLastHitInCover
    {
        get { return Time.time - LastHitInCoverTime; }
    }

    public SAINCoverClass(BotComponent bot)
        : base(bot)
    {
        TickRequirement = ESAINTickState.OnlyNoSleep;
        CoverFinder = bot.GetOrAddComponent<CoverFinderComponent>();
    }

    public override void Init()
    {
        CoverFinder.Init(Bot);
        base.Init();
    }

    public override void ManualUpdate()
    {
        base.ManualUpdate();
        bool active = Bot.HasEnemy;
        ActivateCoverFinder(active);
        if (active)
        {
            createDebug();
        }
    }

    private readonly List<CoverPoint> _coverPoints = [];

    private CoverPoint FindCoverPoint()
    {
        if (CoverPoints.Count == 0)
        {
            return null;
        }

        GetGoodCover(CoverPoints, _coverPoints, Bot.Transform.NavData.Position);
        if (_coverPoints.Count == 0)
        {
            return null;
        }

        _coverPoints.Sort((x, y) => x.PathData.PathLength.CompareTo(y.PathData.PathLength));
        for (int i = 0; i < _coverPoints.Count; i++)
        {
            CoverPoint coverPoint = _coverPoints[i];
            if (Bot.Mover.GoToCoverPoint(coverPoint, _shallSprint, ESprintUrgency.High))
            {
                return coverPoint;
            }
        }

        //Logger.LogWarning($"[{Bot.name}] No Cover Point found, even though there are {_coverPoints.Count} cover points available.");
        return null;
    }

    /// <summary>
    /// Filter coverpoints, only add good ones to the local list, and calc bot distance to them.
    /// </summary>
    private static void GetGoodCover(List<CoverPoint> coverPoints, List<CoverPoint> localList, Vector3 navPos)
    {
        localList.Clear();
        foreach (CoverPoint point in coverPoints)
        {
            if (point == null || point.CoverData.IsBad)
            {
                continue;
            }

            point.DistanceToBot = point.GetDistance(navPos);
            localList.Add(point);
        }
    }

    private bool CheckStartRun(Enemy enemy, out string reason)
    {
        if (enemy == null || !enemy.EnemyKnown)
        {
            reason = "noEnemy";
            return false;
        }

        if (KeepWalkingForFirstAid() || Bot.Decision.SelfActionDecisions.SeekingTreatmentCover && !BotOwner.Memory.IsUnderFire)
        {
            reason = "walking to cover for first aid";
            return false;
        }

        if (Bot.Decision.CurrentSelfDecision != ESelfActionType.None)
        {
            reason = "doing self operation";
            return true;
        }

        if (CoverInUse != null)
        {
            reason = "inCover";
            return false;
        }

        if (!Player.MovementContext.CanSprint)
        {
            reason = "cantSprint";
            return false;
        }

        //if (Bot.Cover.CoverPoints.Count == 0)
        //{
        //    reason = "noCoverPoints";
        //    return false;
        //}
        if (enemy.IsSniper && Bot.Info.PersonalitySettings.General.ENEMYSNIPER_ALWAYS_SPRINT_COVER)
        {
            reason = "EnemySniperRun";
            return true;
        }

        if (_startRunCoverTimer < Time.time)
        {
            reason = "timeToRun";
            return true;
        }

        reason = "dontRunYet";
        return false;
    }

    public bool SprintingToCover
    {
        get { return _shallSprint && Bot.Mover.Moving; }
    }

    private bool _shallSprint;

    public void UpdateCover(Enemy enemy)
    {
        UpdateNativeCover(enemy);
        UpdateTravelFacing(enemy);
    }

    private void UpdateNativeCover(Enemy enemy)
    {
        if (Time.time - _timeLastUpdate < GetInterval())
        {
            return;
        }

        _timeLastUpdate = Time.time;

        if (CoverInUse != null && !CanKeepCover(CoverInUse))
        {
            CoverInUse = null;
        }

        if (CoverPoint_MovingTo != null && !CanKeepCover(CoverPoint_MovingTo))
        {
            CoverPoint_MovingTo = null;
        }

        _shallSprint = CheckStartRun(enemy, out string reason);
        if (Bot.Decision.SelfActionDecisions.SeekingTreatmentCover && TryRelocateForCare(enemy))
        {
            return;
        }

        if (CoverInUse != null)
        {
            // Hold in cover
            //if (!CoverInUse.CoverData.IsBad && CoverPoints.Contains(CoverInUse))
            if (!CoverInUse.CoverData.IsBad)
            {
                Bot.Mover.GoToCoverPoint(CoverInUse, false, ESprintUrgency.High);
                _shallSprint = false;
                SetCoverSeekingState(ECoverSeekingState.HoldInCover);
                return;
            }

            CoverInUse = null;
        }

        // Move to cover
        if (CoverPoint_MovingTo != null)
        {
            if (_shallSprint)
            {
                Bot.Mover.ActivePath?.RequestStartSprint(ESprintUrgency.High, $"runToCover, {reason}");
            }
            else
            {
                Bot.Mover.ActivePath?.RequestEndSprint(ESprintUrgency.High, $"noRunToCover, {reason}");
            }

            var pathStatus = CoverPoint_MovingTo.PathDistanceStatus;
            var straightStatus = CoverPoint_MovingTo.StraightDistanceStatus;
            if (straightStatus == CoverStatus.InCover || pathStatus == CoverStatus.InCover)
            {
                CoverInUse = CoverPoint_MovingTo;
                CoverPoint_MovingTo = null;
                _shallSprint = false;
                SetCoverSeekingState(ECoverSeekingState.HoldInCover);
                return;
            }

            if (CoverPoint_MovingTo != null && Bot.Mover.GoToCoverPoint(CoverPoint_MovingTo, _shallSprint, ESprintUrgency.High))
            {
                SetCoverSeekingState(ECoverSeekingState.MoveTo);
                return;
            }

            // A rejected route is not a destination. Do not retain it across
            // subsequent updates and prevent the search for another point.
            if (Bot.Mover.ActivePath != null || BotOwner.DoorOpener.Interacting || BotOwner.Medecine.Using)
            {
                return;
            }

            CoverPoint_MovingTo = null;
        }

        if (CoverPoint_MovingTo == null)
        {
            CoverPoint_MovingTo = FindCoverPoint();
            if (CoverPoint_MovingTo == null)
            {
                if (Bot.Decision.SelfActionDecisions.SeekingTreatmentCover)
                {
                    Bot.Decision.SelfActionDecisions.DeferTreatmentRoute();
                    SetCoverSeekingState(ECoverSeekingState.NoCover);
                    return;
                }

                const bool AGGRESSIVE_NO_COVER = true;
                if (!(ExposureActive && CurrentEscape(Bot) is { Repeated: true } escape && TryEscapeExposedCover(Bot, escape)))
                {
                    Bot.Mover.DogFight.DogFightMove(AGGRESSIVE_NO_COVER, enemy);
                }

                SetCoverSeekingState(ECoverSeekingState.NoCover);
                _shallSprint = false;
            }
            else
            {
                SetCoverSeekingState(ECoverSeekingState.MoveTo);
            }
        }
    }

    private float GetInterval()
    {
        if (CoverInUse == null && CoverPoint_MovingTo == null)
        {
            return 0.05f;
        }

        if (CoverPoint_MovingTo != null)
        {
            return Bot.Mover.Moving ? 1f : 0.05f;
        }

        if (CoverInUse != null)
        {
            return 0.5f;
        }

        return 0.05f;
    }

    private float _nextCareRouteCheck;

    private bool TryRelocateForCare(Enemy enemy)
    {
        if (
            Time.time < _nextCareRouteCheck
            || CoverInUse == null
            || CoverPoint_MovingTo != null
            || enemy?.LastKnownPosition is not Vector3 known
            || enemy.IsVisible
            || BotOwner.Memory.IsUnderFire
            || BotOwner.Medecine.Using
            || Bot.Medical.TimeSinceShot < .5f
            || BotOwner.DoorOpener.Interacting
        )
        {
            return false;
        }

        _nextCareRouteCheck = Time.time + 2f;
        if (MedicalCoverAtFeet() != null && CanStartTreatmentHere())
        {
            return false;
        }

        // A valid fighting position can leave the torso exposed during treatment.
        // Leave it only after finding a reachable, sheltered alternative.
        GetGoodCover(CoverPoints, _coverPoints, Bot.Transform.NavData.Position);
        _coverPoints.Sort((x, y) => x.PathData.PathLength.CompareTo(y.PathData.PathLength));
        var threat = known + Vector3.up * 1.5f;
        foreach (var point in _coverPoints)
        {
            if (
                point == CoverInUse
                || !CanKeepCover(point)
                || point.Spotted
                || SeasonalCover.FoliageCoverCollider(point.Collider)
                || (point.Position - Bot.Position).sqrMagnitude < 2.25f
                || !SeasonalCover.NearbySolidBetween(point.Position + Vector3.up, threat)
                || !SeasonalCover.NearbySolidBetween(point.Position + Vector3.up * 1.5f, threat)
            )
            {
                continue;
            }

            if (!Bot.Mover.GoToCoverPoint(point, false, ESprintUrgency.High))
            {
                continue;
            }

            CoverInUse = null;
            CoverPoint_MovingTo = point;
            SetCoverSeekingState(ECoverSeekingState.MoveTo);
            return true;
        }

        Bot.Decision.SelfActionDecisions.DeferTreatmentRoute();
        return false;
    }

    private float _timeLastUpdate;

    private void SetCoverSeekingState(ECoverSeekingState behavior)
    {
        if (CoverSeekingState == behavior && behavior != ECoverSeekingState.None)
        {
            return;
        }

        switch (behavior)
        {
            case ECoverSeekingState.Shift:
                throw new NotImplementedException();

            case ECoverSeekingState.MoveTo:
                OnStartMoveToCover();
                break;

            case ECoverSeekingState.None:
                CoverInUse = null;
                CoverPoint_MovingTo = null;
                _shallSprint = false;
                break;

            default:
                break;
        }

        CoverSeekingState = behavior;
    }

    public void StopSeekingCover()
    {
        ReleaseTravelFacing(Bot.GoalEnemy);
        SetCoverSeekingState(ECoverSeekingState.None);
    }

    internal void HoldRelocationPoint(CoverPoint point)
    {
        if (point?.Collider == null || point.Spotted || point.CoverData.IsBad)
        {
            return;
        }

        Vector3 offset = point.Position - Bot.Position;
        if (Mathf.Abs(offset.y) > 1.2f || offset.x * offset.x + offset.z * offset.z >= .49f)
        {
            return;
        }

        CoverInUse = point;
        CoverPoint_MovingTo = null;
        _shallSprint = false;
        SetCoverSeekingState(ECoverSeekingState.HoldInCover);
    }

    private void OnStartMoveToCover()
    {
        _startRunCoverTimer = Time.time + (_runToCoverTime * UnityEngine.Random.Range(_runToCoverTimeRandomMin, _runToCoverTimeRandomMax));
    }

    private const float _runToCoverTime = 1.5f;
    private const float _runToCoverTimeRandomMin = 0.66f;
    private const float _runToCoverTimeRandomMax = 1.33f;
    private float _startRunCoverTimer;

    public CoverPoint CoverPoint_MovingTo { get; private set; }

    private bool CheckMoveToCover(CoverPoint coverPoint, bool sprint)
    {
        if (coverPoint != null && !coverPoint.CoverData.IsBad && Bot.Mover.GoToCoverPoint(coverPoint, sprint, ESprintUrgency.High))
        {
            return true;
        }

        return false;
    }

    public override void Dispose()
    {
        try
        {
            CoverFinder?.Dispose();
        }
        catch { }
        if (_debugCoverObject != null)
        {
            DebugGizmos.DestroyLabel(_debugCoverObject);
            _debugCoverObject = null;
        }

        base.Dispose();
    }

    public CoverPoint FindPointInDirection(Vector3 direction, float dotThreshold = 0.33f, float minDistance = 8f)
    {
        Vector3 botPosition = Bot.Position;
        for (int i = 0; i < CoverPoints.Count; i++)
        {
            CoverPoint point = CoverPoints[i];
            if (point != null && !point.Spotted && !point.CoverData.IsBad)
            {
                Vector3 coverPosition = point.Position;
                Vector3 directionToPoint = botPosition - coverPosition;

                if (
                    directionToPoint.sqrMagnitude > minDistance * minDistance
                    && Vector3.Dot(directionToPoint.normalized, direction.normalized) > dotThreshold
                )
                {
                    return point;
                }
            }
        }

        return null;
    }

    private void createDebug()
    {
#if DEBUG
        if (SAINPlugin.DebugMode && CoverInUse != null)
        {
            DebugGizmos.DrawSphere(CoverInUse.Position, 0.1f, Color.cyan, 0.02f, $"[{Bot.name}] Cover In Use");
            DebugGizmos.DrawLine(CoverInUse.Position, Bot.Position + Vector3.up, Color.cyan, 0.075f, 0.02f, true);
        }
#endif
    }

    public void GetHit(DamageInfo DamageInfo, EBodyPart bodyPart, float floatVal)
    {
        if (CoverInUse != null)
        {
            bool wasSpotted = CoverInUse.Spotted;
            LastHitInCoverTime = Time.time;
            CoverInUse.GetHit(DamageInfo, bodyPart, Bot.GoalEnemy);
            if (CoverInUse.Spotted && !wasSpotted)
            {
                _spottedTime = Time.time + SpottedCoverPoint.SPOTTED_PERIOD;
                OnSpottedInCover?.Invoke();
            }
        }

        AfterCoverDamage(DamageInfo);
    }

    private void AfterCoverDamage(DamageInfo hit)
    {
        if (!ExposureActive || hit.DamageType != EDamageType.Bullet || hit.DidBodyDamage <= 0f || hit.DelayedDamage)
        {
            return;
        }

        ObserveEscapeHit(Bot, CoverInUse, hit);
        if (CoverInUse?.Spotted == true)
        {
            Bot.OnTacticalManeuver("C16", "spotted cover released");
            if (ReferenceEquals(CoverPoint_MovingTo, CoverInUse))
            {
                CoverPoint_MovingTo = null;
            }

            CoverInUse = null;
        }
    }

    public void ActivateCoverFinder(bool value)
    {
        if (value)
        {
            CoverFinder?.LookForCover();
            CurrentCoverFinderState = CoverFinderState.on;
        }

        if (!value)
        {
            CoverFinder?.StopLooking();
            CurrentCoverFinderState = CoverFinderState.off;
        }
    }

    //public void CheckResetCoverInUse()
    //{
    //    if (CoverInUse != null && CoverInUse.CoverData.IsBad)
    //    {
    //        CoverInUse = null;
    //        return;
    //    }
    //
    //    ECombatDecision decision = Bot.Decision.CurrentCombatDecision;
    //    if (decision != ECombatDecision.MoveToCover
    //        && decision != ECombatDecision.RunToCover
    //        && decision != ECombatDecision.Retreat
    //        && decision != ECombatDecision.HoldInCover
    //        && decision != ECombatDecision.ShiftCover)
    //    {
    //        CoverInUse = null;
    //    }
    //}

    public void SortPointsByPathDist()
    {
        CoverFinderComponent.OrderPointsByPathDist(CoverPoints);
    }

    public bool TrySetProneConditional(Enemy enemy)
    {
        var myMoveSettings = Bot.Info.FileSettings.Move;
        var globalMove = GlobalSettingsClass.Instance.Move;

        bool shallProne = myMoveSettings.PRONE_TOGGLE && globalMove.PRONE_TOGGLE && Bot.Mover.Prone.ShallProneHide(enemy);
        if (
            shallProne
            && (
                Bot.Decision.CurrentSelfDecision != ESelfActionType.None
                || (globalMove.PRONE_SUPPRESS_TOGGLE && myMoveSettings.PRONE_SUPPRESS_TOGGLE && Bot.Suppression.IsHeavySuppressed)
            )
        )
        {
            Bot.Mover.Prone.SetProne(true);
            return true;
        }

        //const float minCoverHeightToProne = 0.5f;
        //var point = CoverInUse;
        //if (point != null && shallProne && point.Collider.bounds.size.y < minCoverHeightToProne)
        //{
        //    Bot.Mover.Prone.SetProne(true);
        //    return true;
        //}
        Bot.Mover.Prone.SetProne(false);
        return false;
    }

    public bool CheckLimbsForCover(Enemy enemy)
    {
        if (enemy?.EnemyTransform == null)
        {
            return false;
        }

        var target = enemy.EnemyTransform.WeaponData.WeaponRoot;
        const float rayDistance = 3f;
        if (CheckLimbForCover(BodyPartType.leftLeg, target, rayDistance) || CheckLimbForCover(BodyPartType.leftArm, target, rayDistance))
        {
            return true;
        }
        else if (
            CheckLimbForCover(BodyPartType.rightLeg, target, rayDistance) || CheckLimbForCover(BodyPartType.rightArm, target, rayDistance)
        )
        {
            return true;
        }

        return false;
    }

    private bool CheckLimbForCover(BodyPartType bodyPartType, Vector3 target, float dist = 2f)
    {
        var position = BotOwner.MainParts[bodyPartType].Position;
        Vector3 direction = target - position;
        return Physics.Raycast(position, direction, dist, LayersMaskController.HighPolyWithTerrainMask);
    }

    private DebugLabel _debugCoverObject;
}
