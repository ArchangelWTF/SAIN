using System;
using EFT;
using SAIN.Components;
using SAIN.Models.Enums;
using SAIN.Models.PlayerData;
using SAIN.SAINComponent.SubComponents.CoverFinder;
using UnityEngine;
using UnityEngine.AI;

namespace SAIN.SAINComponent.Classes.Mover;

public class SAINMoverClass : BotComponentClassBase, IBotPathFinder
{
    private const float OFF_NAVMESH_GRACE_TIME = 0.5f;
    private const float OFF_NAVMESH_DIRECT_TIME = 1.75f;
    private const float OFF_NAVMESH_GIVE_UP_TIME = 3f;
    private const float OFF_NAVMESH_MIN_PROGRESS = 0.2f;

    internal Vector3 PathOrigin(Vector3 original)
    {
        var nav = Bot.Transform.NavData;
        return nav.OffSampleEdge && TacticalRoleScope.OwnsNativeCorrections(Bot) ? nav.LastValidHit.position : original;
    }

    public IBotPathData ActivePath
    {
        get { return _activePath; }
    }

    public bool Moving
    {
        get { return _activePath != null && _activePath.Moving; }
    }

    internal void CancelTacticalRoute(NavMeshPath route)
    {
        if (route == null)
        {
            return;
        }
        if (ReferenceEquals(_preparedPath1.NavMeshPath, route))
        {
            _preparedPath1.Cancel();
        }
        if (ReferenceEquals(_preparedPath2.NavMeshPath, route))
        {
            _preparedPath2.Cancel();
        }
    }

    internal bool TryStopForFiringPause(NavMeshPath ownedRoute)
    {
        if (_activePath == null)
        {
            return true;
        }
        if (ownedRoute == null || !ReferenceEquals(_activePath.NavMeshPath, ownedRoute))
        {
            return false;
        }
        var queued = ReferenceEquals(_activePath, _preparedPath1) ? _preparedPath2 : _preparedPath1;
        if (queued.Status == EBotMoveStatus.ReadyToMove)
        {
            return false;
        }
        // Normal cancellation lets the path drive for at least 0.33 s, longer than a short firing pause.
        _activePath.Stop(false, "firing pause");
        return _activePath == null;
    }

    internal IBotPathData FindTacticalRoute(NavMeshPath route)
    {
        if (route == null || _activePath == null)
        {
            return null;
        }
        var queued = ReferenceEquals(_activePath, _preparedPath1) ? _preparedPath2 : _preparedPath1;
        if (queued.Status == EBotMoveStatus.ReadyToMove && ReferenceEquals(queued.NavMeshPath, route))
        {
            return queued;
        }
        return ReferenceEquals(_activePath.NavMeshPath, route) ? _activePath : null;
    }

    public bool Running
    {
        get { return _activePath != null && _activePath.Running; }
    }

    public bool Crawling
    {
        get { return _activePath != null && _activePath.Crawling; }
    }

    public event Action<OperationResult, IBotPathData> OnPathComplete;

    public event Action<BotPathCorner, int, int> OnPathCornerSet;

    public event Action<BotPathCorner, int, int> OnPathCornerComplete;

    public SAINMoverClass(BotComponent bot)
        : base(bot)
    {
        TickRequirement = ESAINTickState.OnlyNoSleep;
        BlindFire = new BlindFireController(bot);
        Lean = new LeanClass(bot);
        Prone = new ProneClass(bot);
        Pose = new PoseClass(bot);
        DogFight = new DogFight(bot);
        _preparedPath1 = new BotPathDataManual(bot, this);
        _preparedPath2 = new BotPathDataManual(bot, this);
    }

    public override void ManualUpdate()
    {
        if (Bot.ActiveLayer is ESAINLayer.Combat or ESAINLayer.AvoidThreat or ESAINLayer.Flashed)
        {
            _lastCombatTime = Time.time;
        }
        Pose.ManualUpdate();
        Lean.ManualUpdate();
        BlindFire.ManualUpdate();

        if (Bot.SAINLayersActive)
        {
#if DEBUG
            if (Bot.CurrentAction == null)
            {
                Logger.LogWarning($"[{Bot.name}] No current action set, cannot update movement and steering!.");
            }
#endif
            Bot.CurrentAction?.UpdateMovement();
            if (ReturnToNavMesh() || !CheckTickPath())
            {
                Bot.CurrentAction?.OnSteeringTicked();
                Bot.Steering.TickPlayerSteering();
            }
        }
        UpdateStance(Time.time);
        base.ManualUpdate();
    }

    // A bot that has left the navmesh cannot get a path, so it walks straight back
    private bool ReturnToNavMesh()
    {
        var navData = Bot.Transform.NavData;
        if (navData.IsOnNavMesh)
        {
            _offNavMeshSince = -1f;
            return false;
        }
        float time = Time.time;
        if (_offNavMeshSince < 0f)
        {
            _offNavMeshSince = time;
            _returnStartDistance = -1f;
            _returnToLastSpot = false;
        }
        float offFor = time - _offNavMeshSince;
        if (offFor > OFF_NAVMESH_GIVE_UP_TIME)
        {
            // The way back can be blocked. The bot's action gets a moment, then the walk back starts over.
            _offNavMeshSince = -1f;
            return false;
        }
        if (offFor < OFF_NAVMESH_GRACE_TIME)
        {
            return false;
        }

        Vector3 target = navData.Position;
        Vector3 toTarget = target - Bot.Position;
        toTarget.y = 0f;
        float distance = toTarget.magnitude;
        if (_returnStartDistance < 0f)
        {
            _returnStartDistance = distance;
        }
        // The closest navmesh can be up a ledge or behind a rail, so the spot the bot left it from is tried next
        if (
            offFor > OFF_NAVMESH_DIRECT_TIME
            && _returnStartDistance - distance < OFF_NAVMESH_MIN_PROGRESS
            && navData.TimeLastOnNavMesh > 0f
        )
        {
            _returnToLastSpot = true;
        }
        if (_returnToLastSpot)
        {
            target = navData.LastOnNavMeshPosition;
        }
        Bot.PlayerComponent.CharacterController.SetTargetMoveDirection(target - Bot.Position, target, Bot.PlayerComponent, 0.33f, 1.33f);
        return true;
    }

    private bool CheckTickPath()
    {
        if (_activePath == null)
        {
            return false;
        }
        if (
            Bot.EnemyController?.GoalEnemy is { IsScavMarksman: true } post
            && Bot.ActiveLayer is ESAINLayer.Combat or ESAINLayer.Squad
            && Bot.Decision.EnemyDecisions.RefusePostApproach(post, stackalloc Vector3[] { _activePath.GetCurrentCorner().Position })
        )
        {
            _activePath.Stop(false, "route below known post");
            return false;
        }
        if (_activePath.PathRecalcRequested && !_activePath.CancelRequested)
        {
            _activePath.PathRecalcRequested = false;
            if (!TriggerRecalcPath())
            {
#if DEBUG
                Logger.LogWarning("Failed to recalculate path, cancelling active path.");
#endif
                _activePath.Cancel();
                return false;
            }
        }
        _activePath.TickPath(Time.fixedDeltaTime, Time.time);
        return true;
    }

    public DogFight DogFight { get; private set; }

    public void PathComplete(OperationResult result, IBotPathData pathData)
    {
        if (!_disposing && result.Success && ReferenceEquals(_activePath, pathData))
        {
            Bot.Decision?.EnemyDecisions.ObserveTacticalArrival(pathData);
        }
        // We are swapping between two preallocated paths, so we need to check which one is active and check if the other one is prepared.
        if (pathData == _preparedPath1)
        {
            //Logger.LogDebug($"[{Bot.name}] Path 1 Completed");
            if (!_disposing && _preparedPath2.Status == EBotMoveStatus.ReadyToMove)
            {
                //Logger.LogDebug($"[{Bot.name}] Path 2 Started");
                _activePath = _preparedPath2;
                _activePath.Start();
            }
            else
            {
                _activePath = null;
            }
        }
        else if (pathData == _preparedPath2)
        {
            //Logger.LogDebug($"[{Bot.name}] Path 2 Completed");
            if (!_disposing && _preparedPath1.Status == EBotMoveStatus.ReadyToMove)
            {
                //Logger.LogDebug($"[{Bot.name}] Path 1 Started");
                _activePath = _preparedPath1;
                _activePath.Start();
            }
            else
            {
                _activePath = null;
            }
        }
        else
        {
            Logger.LogError($"[{Bot.name}] what"); // This should never happen, but if it does...
        }
    }

    private float _offNavMeshSince = -1f;
    private float _returnStartDistance = -1f;
    private bool _returnToLastSpot;
    private BotPathDataManual _activePath;
    private readonly BotPathDataManual _preparedPath1;
    private readonly BotPathDataManual _preparedPath2;

    public bool RunToPoint(
        Vector3 point,
        bool mustHaveCompletePath = true,
        float reachDist = -1,
        ESprintUrgency urgency = ESprintUrgency.Low,
        bool checkSameWay = true
    )
    {
        if (Bot.DoorOpener?.ProtectEntryPath == true)
        {
            return false;
        }
        if (reachDist <= 0)
        {
            reachDist = BASE_DESTINATION_REACH_DIST;
        }

        if ((point - Bot.Transform.NavData.Position).sqrMagnitude <= reachDist * reachDist)
        {
            return true;
        }

        if ((point - Bot.Position).sqrMagnitude <= reachDist * reachDist)
        {
            return true;
        }

        if (checkSameWay && TryUpdatePath(point))
        {
            if (!_activePath.WantToSprint)
            {
                _activePath.RequestStartSprint(urgency, "path updated");
            }
            _activePath.SetDestinationReachDistance(reachDist);
            return true;
        }

        if (Bot.Mover.CanGoToPoint(point, out NavMeshPath path, mustHaveCompletePath))
        {
            return TriggerNewMove(path.corners, point, true, urgency, path, reachDist);
        }
        return false;
    }

    public bool RunToPointByWay(
        NavMeshPath path,
        bool mustHaveCompletePath = true,
        float reachDist = -1,
        ESprintUrgency urgency = ESprintUrgency.Low,
        bool checkSameWay = true
    )
    {
        if (Bot.DoorOpener?.ProtectEntryPath == true)
        {
            return false;
        }
        if (path == null)
        {
            return false;
        }

        if (path.status == NavMeshPathStatus.PathInvalid)
        {
            return false;
        }

        if (mustHaveCompletePath && path.status != NavMeshPathStatus.PathComplete)
        {
            return false;
        }

        Vector3[] pathCorners = path.corners;
        if (pathCorners.Length <= 1)
        {
            return false;
        }

        Vector3 lastCorner = pathCorners[pathCorners.Length - 1];
        if (reachDist <= 0)
        {
            reachDist = BASE_DESTINATION_REACH_DIST;
        }

        if ((lastCorner - Bot.Transform.NavData.Position).sqrMagnitude <= reachDist * reachDist)
        {
            return true;
        }

        if ((lastCorner - Bot.Position).sqrMagnitude <= reachDist * reachDist)
        {
            return true;
        }

        if (checkSameWay && TryUpdatePath(lastCorner))
        {
            if (!_activePath.WantToSprint)
            {
                _activePath.RequestStartSprint(urgency, "path updated");
            }

            _activePath.SetDestinationReachDistance(reachDist);
            return true;
        }
        return TriggerNewMove(pathCorners, lastCorner, true, urgency, path, reachDist);
    }

    private const float BASE_DESTINATION_REACH_DIST = 0.5f;

    public bool WalkToPoint(Vector3 point, bool mustHaveCompletePath = true, float reachDist = -1, bool checkSameWay = true)
    {
        if (Bot.DoorOpener?.ProtectEntryPath == true)
        {
            return false;
        }
        if (reachDist <= 0)
        {
            reachDist = BASE_DESTINATION_REACH_DIST;
        }

        if ((point - Bot.Transform.NavData.Position).sqrMagnitude <= reachDist * reachDist)
        {
            return true;
        }

        if ((point - Bot.Position).sqrMagnitude <= reachDist * reachDist)
        {
            return true;
        }

        if (checkSameWay && TryUpdatePath(point))
        {
            if (_activePath.WantToSprint)
            {
                _activePath.RequestEndSprint(ESprintUrgency.None, "path updated");
            }

            return true;
        }
        if (Bot.Mover.CanGoToPoint(point, out NavMeshPath path, mustHaveCompletePath))
        {
            return TriggerNewMove(path.corners, point, false, ESprintUrgency.None, path, reachDist);
        }
        return false;
    }

    public bool WalkToPointByWay(NavMeshPath path, bool mustHaveCompletePath = true, float reachDist = -1, bool checkSameWay = true)
    {
        if (Bot.DoorOpener?.ProtectEntryPath == true)
        {
            return false;
        }
        if (path == null)
        {
            return false;
        }

        if (path.status == NavMeshPathStatus.PathInvalid)
        {
            return false;
        }

        if (mustHaveCompletePath && path.status == NavMeshPathStatus.PathPartial)
        {
            return false;
        }

        Vector3[] pathCorners = path.corners;
        if (pathCorners.Length <= 1)
        {
            return false;
        }

        Vector3 lastCorner = pathCorners[pathCorners.Length - 1];
        if (reachDist <= 0)
        {
            reachDist = BASE_DESTINATION_REACH_DIST;
        }

        if ((lastCorner - Bot.Transform.NavData.Position).sqrMagnitude <= reachDist * reachDist)
        {
            return true;
        }

        if ((lastCorner - Bot.Position).sqrMagnitude <= reachDist * reachDist)
        {
            return true;
        }

        if (checkSameWay && TryUpdatePath(lastCorner))
        {
            if (_activePath.WantToSprint)
            {
                _activePath.RequestEndSprint(ESprintUrgency.None, "path updated");
            }
            return true;
        }

        return TriggerNewMove(pathCorners, lastCorner, false, ESprintUrgency.None, path, reachDist);
    }

    private bool TryUpdatePath(Vector3 point)
    {
        return _preparedPath1.TryUpdatePath(point) || _preparedPath2.TryUpdatePath(point);
    }

    private bool TriggerNewMove(
        Vector3[] pathCorners,
        Vector3 point,
        bool shallSprint,
        ESprintUrgency urgency,
        NavMeshPath path,
        float reachDist
    )
    {
        if (pathCorners.Length < 2)
        {
            return false;
        }
        if (
            Bot.EnemyController?.GoalEnemy is { IsScavMarksman: true } post
            && Bot.ActiveLayer is ESAINLayer.Combat or ESAINLayer.Squad
            && Bot.Decision.EnemyDecisions.RefusePostApproach(post, pathCorners.AsSpan(1))
        )
        {
            return false;
        }

        var previous = _activePath;
        var next = ReferenceEquals(previous, _preparedPath1) ? _preparedPath2 : _preparedPath1;
        previous?.Cancel();
        next.Initialize(Bot.NavMeshPosition, point, shallSprint, urgency, pathCorners, path);
        next.SetDestinationReachDistance(reachDist);
        next.PathStatus = path.status;
        if (previous != null)
        {
            return true;
        }
        _activePath = next;
        next.Start();
        return true;
    }

    private bool TriggerRecalcPath()
    {
        if (_activePath == null)
        {
            return false;
        }

        if (_activePath.WantToSprint)
        {
            return RunToPoint(_activePath.Destination, true, -1, _activePath.SprintUrgency, true);
        }

        return WalkToPoint(_activePath.Destination, true, -1, false);
    }

    private float _lastCombatTime = float.NegativeInfinity;

    internal bool HoldingPostCombatReady
    {
        get
        {
            float sinceCombat = Time.time - _lastCombatTime;
            var settings = GlobalSettings.General;
            return settings.HoldPostCombatReady
                && sinceCombat >= 0f
                && sinceCombat <= settings.PostCombatReadySeconds
                && TacticalRoleScope.Supports(Bot)
                && TacticalIntegration.Allows(Bot);
        }
    }

    private bool WantsPatrolStance()
    {
        if (HoldingPostCombatReady)
        {
            return false;
        }
        return !Player.MovementContext.IsSprintEnabled
            && Bot.GoalEnemy == null
            && (BotOwner.Mover.CurrentState != EBotMoverState.NearDoor && !BotOwner.DoorOpener.Interacting) // Door interact animations won't play
            && (Player.HandsController is Player.FirearmController fireCont && !fireCont.IsInRemoveOperation()); // Gets stuck indefinitely in operation
    }

    private bool CanSetPatrol()
    {
        if (BotOwner.WeaponManager?.Reload?.Reloading == true)
        {
            return false;
        }

        if (BotOwner.Medecine?.Using == true)
        {
            return false;
        }

        // Credit to Fontaine, these checks are taken from realism mod's code.
        if (
            Player.HandsController is Player.FirearmController firearmController
            && !firearmController.IsAiming
            && !firearmController.IsInReloadOperation()
            && !firearmController.IsInventoryOpen()
            && !firearmController.IsInInteractionStrictCheck()
            && !firearmController.IsInSpawnOperation()
            && !firearmController.IsHandsProcessing()
        )
        {
            return true;
        }
        return false;
    }

    public override void Dispose()
    {
        _disposing = true;
        _preparedPath1?.Dispose();
        _preparedPath2?.Dispose();
        base.Dispose();
    }

    private bool _disposing;

    public BlindFireController BlindFire { get; private set; }
    public LeanClass Lean { get; private set; }
    public PoseClass Pose { get; private set; }
    public ProneClass Prone { get; private set; }

    public bool CrawlToPoint(Vector3 point, bool mustHaveCompletePath = true)
    {
        throw new NotImplementedException();
    }

    public bool CanGoToPoint(Vector3 point, out NavMeshPath path, bool mustHaveCompletePath = true, float navSampleRange = 0.5f)
    {
        if (
            !float.IsFinite(point.x)
            || !float.IsFinite(point.y)
            || !float.IsFinite(point.z)
            || !float.IsFinite(navSampleRange)
            || navSampleRange < 0f
            || Bot == null
            || Bot.IsDead
            || Bot.GameEnding
        )
        {
            path = null;
            return false;
        }
        var navData = Bot.Transform.NavData;
        if (!navData.IsOnNavMesh)
        {
            path = null;
            return false;
        }
        if (NavMesh.SamplePosition(point, out NavMeshHit targetHit, navSampleRange, -1))
        {
            path = new NavMeshPath();
            if (NavMesh.CalculatePath(PathOrigin(navData.Position), targetHit.position, -1, path) && path.corners.Length > 1)
            {
                if (mustHaveCompletePath && path.status != NavMeshPathStatus.PathComplete)
                {
                    return false;
                }
                return true;
            }
        }
        path = null;
        return false;
    }

    public bool GoToCoverPoint(CoverPoint point, bool sprint, ESprintUrgency urgency = ESprintUrgency.Low)
    {
        if (!Bot.Cover.CanKeepCover(point))
        {
            return false;
        }
        if (
            Bot.Cover.CoverFinder.UsesCompletedResults
            && (point == null || point.Collider == null || point.CoverData.IsBad || point.Spotted)
        )
        {
            return false;
        }
        if (CanGoToCoverPoint(point, Bot.Transform.NavData))
        {
            if (sprint)
            {
                return RunToPointByWay(point.PathData.Path, true, -1, urgency);
            }

            return WalkToPointByWay(point.PathData.Path);
        }
        else
        {
            //Logger.LogDebug("cant go to point");
        }
        return false;
    }

    private bool CanGoToCoverPoint(CoverPoint point, PlayerNavData navData)
    {
        //if (point.GetDistance(navData.Position) < BASE_DESTINATION_REACH_DIST * BASE_DESTINATION_REACH_DIST) return false;
        if (navData.IsOnNavMesh)
        {
            PathData coverPathData = point.PathData;
            if (coverPathData.TimeSinceLastUpdated > 0.5f)
            {
                coverPathData.Path.ClearCorners();
                NavMesh.CalculatePath(PathOrigin(navData.Position), point.Position, -1, coverPathData.Path);
            }
            if (coverPathData.Path.status == NavMeshPathStatus.PathComplete)
            {
                return true;
            }
        }
        return false;
    }

    private bool TryRecalcCoverPointPath(CoverPoint point, PlayerNavData navData, PathData coverPathData)
    {
        coverPathData.Path.ClearCorners();
        if (
            NavMesh.CalculatePath(PathOrigin(navData.Position), point.Position, -1, coverPathData.Path)
            && coverPathData.Path.status == NavMeshPathStatus.PathComplete
        )
        {
            return true;
        }
#if DEBUG
#endif
        Logger.LogDebug($"Failed to recalculate path to cover point, path status: {coverPathData.Path.status}");
        return false;
    }

    public bool SetTargetPose(float pose)
    {
        return Pose.SetTargetPose(pose);
    }

    public void SetTargetMoveSpeed(float speed)
    {
        PlayerComponent.CharacterController.SetTargetMoveSpeed(speed);
    }

    public void Stop()
    {
        BotOwner?.Mover?.Stop();
        _activePath?.Cancel();
    }

    public void PauseMovement(float forDuration)
    {
        _activePath?.Pause(forDuration);
    }

    public void RecalcPath()
    {
        if (_activePath != null)
        {
            _activePath.PathRecalcRequested = true;
        }
    }

    public bool TryJump()
    {
        if (Bot.Medical?.ProtectPosture == true)
        {
            return false;
        }
        if (_nextJumpTime < Time.time && Player.MovementContext?.CanJump == true)
        {
            _nextJumpTime = Time.time + 0.5f;
            Player.MovementContext?.TryJump();
            TimeLastJumped = Time.time;
            return true;
        }
        return false;
    }

    public bool TryVault()
    {
        bool vaulted = Player?.MovementContext?.TryVaulting() == true;
        if (vaulted)
        {
            TimeLastVaulted = Time.time;
        }
        return vaulted;
    }

    public float TimeLastJumped { get; private set; }
    public float TimeLastVaulted { get; private set; }

    private void UpdateStance(float time)
    {
        if (_nextChangeStanceTime < time)
        {
            _nextChangeStanceTime = time + CHANGE_STANCE_INTERVAL;

            MovementContext movementContext = Player.MovementContext;
            if (movementContext != null)
            {
                bool wantToPatrolStance = WantsPatrolStance();
                if (wantToPatrolStance != movementContext._isInPatrol)
                {
                    // If we are in left stance and want to patrol, reset back to normal  before setting patrol next update.
                    //if (wantToPatrolStance && leftStance?.LeftStance == true)
                    //{
                    //    leftStance.ToggleLeftStance();
                    //    return;
                    //}
                    bool before = movementContext._isInPatrol;
                    movementContext.SetPatrol(wantToPatrolStance && CanSetPatrol());
                    var journal = Bot.DiagnosticJournal;
                    if (journal != null && (before != movementContext._isInPatrol || journal.Sample(Bot.ProfileId, "H05")))
                    {
                        journal.Detail(
                            Bot,
                            "H05",
                            "patrol-stance",
                            new
                            {
                                requested = wantToPatrolStance,
                                before,
                                observed = movementContext._isInPatrol,
                                postCombatHold = HoldingPostCombatReady,
                            }
                        );
                    }
                    return;
                }

                LeftStanceController leftStanceController = movementContext.LeftStanceController;
                if (leftStanceController != null && leftStanceController.LeftStance != _wantLeftStance)
                {
                    leftStanceController.ToggleLeftStance();
                }
            }
        }
    }

    private void CheckSetBotToNavMesh()
    {
        if (Player.UpdateQueue != EUpdateQueue.Update)
        {
            return;
        }
        // Is the bot currently Moving somewhere?
        if (Moving || BotOwner.Mover.HasPathAndNoComplete)
        {
            _movingTime = Time.time + 1f;
            return;
        }
        if (_movingTime > Time.time)
        {
            return;
        }
        // Did the bot jump recently?
        if (Time.time - TimeLastJumped < _timeAfterJumpVaultReset)
        {
            return;
        }
        // Did the bot vault recently?
        if (Time.time - TimeLastVaulted < _timeAfterJumpVaultReset)
        {
            return;
        }
        // Is the bot currently falling?
        if (!Player.MovementContext.IsGrounded)
        {
            _ungroundedTime = Time.time + 1f;
            return;
        }
        if (_ungroundedTime < Time.time) { }
    }

    public void PathCornerSet(BotPathCorner corner, int index, int totalCorners)
    {
        OnPathCornerSet?.Invoke(corner, index, totalCorners);
    }

    public void PathCornerComplete(BotPathCorner corner, int index, int totalCorners)
    {
        OnPathCornerComplete?.Invoke(corner, index, totalCorners);
    }

    public void PathSteeringTicked(BotPathCorner corner, int index, int totalCorners)
    {
        Bot.CurrentAction?.OnSteeringTicked();
        Bot.Steering.TickPlayerSteering();
    }

    private float _ungroundedTime;
    private float _movingTime;

    private readonly float _timeAfterJumpVaultReset = 1.25f;

    private bool _wantLeftStance
    {
        get { return Lean.LeanAngleValue.TargetValue < 0; }
    }

    private float _nextJumpTime = 0f;

    private const float CHANGE_STANCE_INTERVAL = 0.25f;
    private float _nextChangeStanceTime;
}
