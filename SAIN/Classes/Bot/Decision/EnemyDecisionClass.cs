using System.Text;
using EFT;
using SAIN.Components;
using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.GlobalSettings.Categories.General;
using SAIN.Preset.Shared.Models.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.Classes.Search;
using UnityEngine;
using UnityEngine.AI;

namespace SAIN.SAINComponent.Classes.Decision;

public partial class EnemyDecisionClass : BotBase
{
    private float _nextShiftDiagnostic;
    private static readonly float RushEnemyMaxPathDistance = 10f;
    private static readonly float RushEnemyMaxPathDistanceSprint = 20f;
    private static readonly float RushEnemyLowAmmoRatio = 0.5f;
    private const float FREEZE_MAX_DISTANCE = 70;
    private const float FREEZE_MIN_TIMESINCESEEN = 240f;
    private const float FREEZE_MAX_TIMESINCEHEARD = 80f;
    private const float MOVE_TO_ENGAGE_MAX_TIME_SINCE_KNOWN = 60f;

    public SearchReasonsStruct DebugSearchReasons { get; private set; }
    public float FrozenDuration { get; private set; }
    public float TimeToUnfreeze { get; private set; }
    public StringBuilder DecisionReasons { get; } = new StringBuilder();
    public bool ShiftCoverComplete { get; set; }
    public bool? DebugShallSearch { get; set; }

    public Vector3? FiringPosition
    {
        get { return _selectedLossDestination ?? _firingPositionFinder.Position; }
    }

    public EnemyDecisionClass(BotComponent sain)
        : base(sain)
    {
        _firingPositionFinder = new FiringPositionFinder(sain);
    }

    private readonly FiringPositionFinder _firingPositionFinder;

    public bool GetDecision(out ECombatDecision result, Enemy enemy, EnemyList knownEnemies)
    {
        ReplayPush = null;
        _selectedLossDestination = null;
        _selectedPost = false;
        LossWatchPoint = null;
        if (enemy == null)
        {
            result = ECombatDecision.None;
            return false;
        }
#if DEBUG
        if (SAINPlugin.DebugMode)
        {
            DecisionReasons.Clear();
        }
#endif

        BotWeaponManager weaponManager = BotOwner.WeaponManager;
        bool tacticsAllowed = TacticalRoleScope.Supports(Bot) && TacticalIntegration.Allows(Bot);
        bool nativeHandsBusy =
            weaponManager == null
            || weaponManager.Selector?.IsChanging == true
            || weaponManager.Grenades?.ThrowindNow == true
            || Bot.Player.HandsController is IMedsController or IGrenadeController;
        ObserveOutcome(enemy, tacticsAllowed, nativeHandsBusy || !weaponManager.HaveBullets || weaponManager.Reload.Reloading);
        if (tacticsAllowed && !nativeHandsBusy && !weaponManager.HaveBullets && !weaponManager.Reload.Reloading && TryDryWithdrawal(enemy))
        {
            result = ECombatDecision.SeekCover;
            RequestTactic(enemy, result, "A14-CLIENT");
            return true;
        }
        if (weaponManager == null || !weaponManager.HaveBullets || weaponManager.Reload.Reloading)
        {
            result = ECombatDecision.Retreat;
            return true;
        }

        string reason = string.Empty;
#if DEBUG
        if (SAINPlugin.DebugMode)
        {
            DecisionReasons.AppendLine($"1. I've Got Bullets.");
        }
#endif

        if (tacticsAllowed && GlobalSettings.General.TacticalEnvironment.Relocation)
        {
            Bot.ActiveContactMotion()?.RememberIncoming(enemy);
        }
        if (tacticsAllowed && Bot.DoorTactic.ShallEmergencyRetreat(enemy, out reason))
        {
            result = Bot.DoorTactic.RecoveryDecision;
            RequestTactic(enemy, result, "D13");
            return true;
        }

        if (tacticsAllowed && Bot.DoorOpener.HasTacticalEntry)
        {
            result = Bot.DoorOpener.TacticalEntryDecision;
            RequestTactic(enemy, result, "D15");
            return true;
        }

        if (nativeHandsBusy)
        {
            _sight.Clear();
        }
        if (tacticsAllowed && !nativeHandsBusy && !Bot.DoorTactic.Active && Bot.ContactMotion?.FeintPullBack(enemy) == true)
        {
            result = ECombatDecision.Retreat;
            RequestTactic(enemy, result, "M14");
            return true;
        }
        if (tacticsAllowed && !nativeHandsBusy && !Bot.DoorTactic.Active && TryAvoidFight(enemy, out result))
        {
            RequestTactic(enemy, result, "A14-CLIENT");
            return true;
        }
        if (tacticsAllowed && !nativeHandsBusy && !Bot.DoorTactic.Active && TryReactToLoss(enemy, out result))
        {
            RequestTactic(enemy, result, "S05");
            return true;
        }
        if (tacticsAllowed && !nativeHandsBusy && !Bot.DoorTactic.Active && Bot.AfterContact.CoverMateInCombat(Bot))
        {
            result = ECombatDecision.Freeze;
            RequestTactic(enemy, result, "S04");
            return true;
        }
        if (enemy.IsScavMarksman && tacticsAllowed && !nativeHandsBusy && !Bot.DoorTactic.Active && ShouldRepositionForPost(enemy))
        {
            _selectedPost = true;
            result = ECombatDecision.MoveToEngage;
            RequestTactic(enemy, result, "X-OPEN");
            return true;
        }
        if (tacticsAllowed && !nativeHandsBusy && KeepLastSeenAngle(enemy, knownEnemies, out result))
        {
            RequestTactic(enemy, result, "A03");
            return true;
        }

        bool canTakeAggressiveAction = CanBeAggressive(ref reason);
        if (tacticsAllowed && canTakeAggressiveAction && !nativeHandsBusy && Bot.DoorTactic.TryResumeInterruptedDoor(enemy))
        {
            result = ECombatDecision.DoorTactic;
            RequestTactic(enemy, result, "D12");
            return true;
        }
#if DEBUG
        if (SAINPlugin.DebugMode)
        {
            DecisionReasons.AppendLine($"2. CanTakeAggroActions?: [{canTakeAggressiveAction}, {reason}]");
        }
#endif

        if (tacticsAllowed && Bot.ContactMotion?.CanContinueRelocation(enemy) == true)
        {
            result = ECombatDecision.Freeze;
            RequestTactic(enemy, result, "M13");
            return true;
        }

        if (
            tacticsAllowed
            && !nativeHandsBusy
            && canTakeAggressiveAction
            && !Bot.DoorTactic.Active
            && Bot.ActiveContactMotion()?.SelectCoverAction(enemy) is string coverFeature
        )
        {
            result = ECombatDecision.Freeze;
            RequestTactic(enemy, result, coverFeature);
            return true;
        }
        if (
            tacticsAllowed
            && canTakeAggressiveAction
            && !nativeHandsBusy
            && !Bot.DoorTactic.Active
            && Bot.SquadCombat.ShallUse(enemy, out reason)
        )
        {
            result = ECombatDecision.SquadTactic;
            return true;
        }
        if (tacticsAllowed && canTakeAggressiveAction && TryCombatUtility(enemy, knownEnemies, nativeHandsBusy, out result))
        {
            RequestTactic(
                enemy,
                result,
                result == ECombatDecision.DoorTactic ? "D01"
                    : _choseVisible ? "A02"
                    : "A01"
            );
            return true;
        }
        _tacticalEnemy = null;

        bool shallShoot = shallStandAndShoot(enemy, out reason, knownEnemies);
#if DEBUG
        if (SAINPlugin.DebugMode)
        {
            DecisionReasons.AppendLine($"2. Shall Shoot: [{shallShoot}, {reason}]");
        }
#endif
        if (shallShoot)
        {
            if (Bot.Decision.CurrentCombatDecision != ECombatDecision.StandAndShoot)
            {
                Bot.Info.CalcHoldGroundDelay();
            }
            result = ECombatDecision.StandAndShoot;
            return true;
        }
        bool shallShootDistant = shallShootDistantEnemy(enemy, out reason);
#if DEBUG
        if (SAINPlugin.DebugMode)
        {
            DecisionReasons.AppendLine($"3. Shall Shoot Distant: [{shallShootDistant}, {reason}]");
        }
#endif
        if (shallShootDistant)
        {
            result = ECombatDecision.ShootDistantEnemy;
            return true;
        }

        if (canTakeAggressiveAction)
        {
            bool shallRush = shallRushEnemy(enemy, out reason);
#if DEBUG
            if (SAINPlugin.DebugMode)
            {
                DecisionReasons.AppendLine($"4. Shall Rush: [{shallRush}, {reason}]");
            }
#endif
            if (shallRush)
            {
                if (tacticsAllowed && Bot.DoorTactic.Active)
                {
                    Bot.DoorTactic.End("rushInstead");
                }
                SetPushContext(enemy, reason);
                result = ECombatDecision.RushEnemy;
                return true;
            }

            if (tacticsAllowed && Bot.DoorTactic.ShallUse(enemy, out reason))
            {
                result = ECombatDecision.DoorTactic;
                return true;
            }

            bool shallThrowNade = shallThrowGrenade(enemy, out reason);
#if DEBUG
            if (SAINPlugin.DebugMode)
            {
                DecisionReasons.AppendLine($"5. Shall Throw Nade: [{shallThrowNade}, {reason}]");
            }
#endif
            if (shallThrowNade)
            {
                result = ECombatDecision.ThrowGrenade;
                return true;
            }

            bool moveToEngage = ShallMoveToEngage(enemy, out reason);
#if DEBUG
            if (SAINPlugin.DebugMode)
            {
                DecisionReasons.AppendLine($"6. Shall Move To Engage: [{moveToEngage}, {reason}]");
            }
#endif
            if (moveToEngage)
            {
                result = ECombatDecision.MoveToEngage;
                return true;
            }

            bool search = shallSearch(enemy, out reason);
#if DEBUG
            if (SAINPlugin.DebugMode)
            {
                DecisionReasons.AppendLine($"6. Shall Search: [{search}, {reason}]");
            }
#endif
            if (search)
            {
                if (tacticsAllowed && Bot.DoorTactic.ShallClearOnSearch(enemy, out reason))
                {
                    result = ECombatDecision.DoorTactic;
                    return true;
                }
                if (Bot.Decision.CurrentCombatDecision != ECombatDecision.Search)
                {
                    enemy.Status.NumberOfSearchesStarted++;
                }
                result = ECombatDecision.Search;
                return true;
            }
        }

        bool freeze = shallFreezeAndWait(enemy, out reason);
#if DEBUG
        if (SAINPlugin.DebugMode)
        {
            DecisionReasons.AppendLine($"7. Shall Freeze: [{freeze}, {reason}]");
        }
#endif
        if (freeze)
        {
            result = ECombatDecision.Freeze;
            return true;
        }

        bool shift = shallShiftCover(enemy, out reason);
#if DEBUG
        if (SAINPlugin.DebugMode)
        {
            DecisionReasons.AppendLine($"8. Shall Shift Cover: [{shift}, {reason}]");
        }
#endif
        if (shift)
        {
            result = ECombatDecision.ShiftCover;
            return true;
        }

#if DEBUG
        if (SAINPlugin.DebugMode)
        {
            DecisionReasons.AppendLine($"8. Seek Cover: [{true}, {Bot.Cover.CoverSeekingState}]");
        }
#endif
        if (tacticsAllowed && !nativeHandsBusy && GlobalSettings.General.UseHiddenContactTactics && HoldWithoutCover(enemy, knownEnemies))
        {
            result = ECombatDecision.Freeze;
            return true;
        }
        _hiddenFallback = false;
        MarkNativeFallback(enemy);
        result = ECombatDecision.SeekCover;
        return true;
    }

    private bool CanBeAggressive(ref string reason)
    {
        bool canTakeAggressiveAction = true;
        var suppState = Bot.Suppression.CurrentState;
        switch (suppState)
        {
            case ESuppressionState.Extreme:
            case ESuppressionState.Heavy:
                canTakeAggressiveAction = false;
#if DEBUG
                reason = $"Suppressed [{suppState}]";
#endif
                break;

            default:
                break;
        }

        return canTakeAggressiveAction;
    }

    private bool shallFreezeAndWait(Enemy enemy, out string reason)
    {
        if (Bot.Info.PersonalitySettings.Search.HeardFromPeaceBehavior != EHeardFromPeaceBehavior.Freeze)
        {
            reason = "wontFreeze";
            return false;
        }
        if (!enemy.Hearing.EnemyHeardFromPeace)
        {
            reason = "notHeardFromPeace";
            return false;
        }
        if (!Bot.Memory.Location.IsIndoors)
        {
            reason = "outside";
            return false;
        }
        if (enemy.Seen && enemy.TimeSinceSeen < FREEZE_MIN_TIMESINCESEEN)
        {
            reason = "seenRecent";
            return false;
        }
        if (enemy.TimeSinceLastKnownUpdated > FREEZE_MAX_TIMESINCEHEARD)
        {
            reason = "haventHeard";
            return false;
        }
        if (enemy.KnownPlaces.BotDistanceFromLastKnown > FREEZE_MAX_DISTANCE)
        {
            reason = "tooFar";
            return false;
        }

        if (Bot.Decision.CurrentCombatDecision != ECombatDecision.Freeze)
        {
            float timeToFreeze = UnityEngine.Random.Range(10f, 120f) / Bot.Info.AggressionMultiplier;
            FrozenDuration = timeToFreeze;
            TimeToUnfreeze = Time.time + timeToFreeze;
        }

        if (TimeToUnfreeze < Time.time)
        {
            reason = "frozenTooLong";
            return false;
        }
        reason = "timeForFreeze";
        return true;
    }

    private bool shallThrowGrenade(Enemy enemy, out string reason)
    {
        return Bot.Grenade.GrenadeThrowDecider.GetDecision(enemy, out reason);
    }

    internal string ReplayPush { get; private set; }

    private void SetPushContext(Enemy enemy, string reason)
    {
        ReplayPush = reason switch
        {
            "enemyHurtBad" or "enemyHurtAndProne" => "SAIN:Action:Pushing:Target looks badly hurt",
            "heardOpportunity" => "SAIN:Action:Pushing:Heard an opening",
            "enemyVulnerable" => enemy.Status.VulnerableAction switch
            {
                EEnemyAction.Healing or EEnemyAction.UsingSurgery => "SAIN:Action:Pushing:Target is healing",
                EEnemyAction.Reloading => "SAIN:Action:Pushing:Target is reloading",
                EEnemyAction.Looting => "SAIN:Action:Pushing:Target is looting",
                _ => "SAIN:Action:Pushing:Target looks vulnerable",
            },
            _ => null,
        };
    }

    private bool shallRushEnemy(Enemy enemy, out string reason)
    {
        var health = Bot.Memory.Health.HealthStatus;
        if (health == ETagStatus.Dying)
        {
            reason = "imDying";
            return false;
        }
        if (enemy.Path.PathToEnemyStatus != UnityEngine.AI.NavMeshPathStatus.PathComplete)
        {
            reason = "incompletePath";
            return false;
        }
        if (Bot.Decision.SelfActionDecisions.LowOnAmmo(RushEnemyLowAmmoRatio))
        {
            reason = "lowAmmo";
            return false;
        }
        var opportunities = SAINPlugin.LoadedPreset.GlobalSettings.General.HeardOpportunities;
        bool personal = opportunities.Enabled && TacticalRoleScope.Supports(Bot) && TacticalIntegration.Allows(Bot);
        if (
            personal
            && enemy.Events.PersonalOpportunity.HasEpisode
            && enemy.EnemyKnown
            && enemy.Status.VulnerableAction != EEnemyAction.HasGrenade
            && Bot.Info.PersonalitySettings.Rush.CanRushEnemyReloadHeal
            && enemy.Events.PersonalOpportunity.Reachable(
                UnityEngine.Time.time,
                enemy.Path.PathLength,
                Bot.Info.Personality,
                BotOwner.Memory.IsUnderFire,
                HasOtherVisibleThreat(enemy),
                opportunities
            )
        )
        {
            reason = "heardOpportunity";
            return true;
        }
        if (!checkInRangeForRush(enemy))
        {
            reason = "outOfRange";
            return false;
        }
        if (
            enemy.Hearing.EnemyHeardFromPeace
            && Bot.Info.PersonalitySettings.Search.HeardFromPeaceBehavior == EHeardFromPeaceBehavior.Charge
        )
        {
            reason = "heardFromPeaceCharge";
            return true;
        }
        if (!Bot.Info.PersonalitySettings.Rush.CanRushEnemyReloadHeal)
        {
            reason = "cantRush";
            return false;
        }

        var vulnerableAction = enemy.Status.VulnerableAction;
        if (
            vulnerableAction != EEnemyAction.None
            && (
                !personal
                || vulnerableAction != EEnemyAction.HasGrenade && (enemy.IsVisible || !enemy.Events.PersonalOpportunity.HasEpisode)
            )
        )
        {
            reason = "enemyVulnerable";
            return true;
        }
        ETagStatus enemyHealth = enemy.EnemyPlayer.HealthStatus;
        if (enemyHealth == ETagStatus.Dying)
        {
            reason = "enemyHurtBad";
            return true;
        }
        if (enemyHealth == ETagStatus.BadlyInjured && enemy.EnemyPlayer.IsInPronePose)
        {
            reason = "enemyHurtAndProne";
            return true;
        }
        reason = "notGoodTimeTo";
        return false;
    }

    private bool HasOtherVisibleThreat(Enemy target)
    {
        foreach (var other in Bot.EnemyController.KnownEnemies)
        {
            if (other != null && other != target && other.EnemyKnown && other.IsVisible)
            {
                return true;
            }
        }
        return false;
    }

    private bool checkInRangeForRush(Enemy enemy)
    {
        EEnemyAction vulnerableAction = enemy.Status.VulnerableAction;
        float modifier = vulnerableAction == EEnemyAction.UsingSurgery ? 2f : 1f;
        if (enemy.Path.PathLength < RushEnemyMaxPathDistance * modifier)
        {
            return true;
        }
        if (enemy.Path.PathLength < RushEnemyMaxPathDistanceSprint * modifier && BotOwner.CanSprintPlayer)
        {
            return true;
        }
        return false;
    }

    private bool shallShiftCover(Enemy enemy, out string reason)
    {
        if (Bot.Info.PersonalitySettings.Cover.CanShiftCoverPosition == false)
        {
            reason = "cantShift";
            return false;
        }
        if (Bot.Suppression.IsSuppressed)
        {
            reason = "suppressed";
            return false;
        }

        if (ContinueShiftCover())
        {
            reason = "continueShift";
            return true;
        }

        if (Bot.Cover.WaitForShiftCandidate())
        {
            reason = "no-native-shift-candidate";
            if (Logger.DebugEnabled && Time.time >= _nextShiftDiagnostic)
            {
                _nextShiftDiagnostic = Time.time + 5f;
                Logger.LogDebug($"{Bot.ProfileId} kept SeekCover: {reason}");
            }
            var journal = Bot.DiagnosticJournal;
            if (journal?.Sample(Bot.ProfileId, "cover-shift") == true)
            {
                journal.Detail(Bot, "cover-shift", reason, new { candidates = Bot.Cover.CoverPoints.Count });
            }
            return false;
        }
        float waitFactor = Bot.Info.PersonalitySettings.Cover.ShiftCoverTimeMultiplier;
        if (
            Bot.Cover.CoverInUse != null
            && Bot.Decision.TimeSinceChangeDecision > ShiftCoverChangeDecisionTime * waitFactor
            && TimeForNewShift < Time.time
        )
        {
            if (enemy != null)
            {
                if (enemy.Seen && !enemy.IsVisible && enemy.TimeSinceSeen > ShiftCoverTimeSinceSeen * waitFactor)
                {
                    TimeForNewShift = Time.time + ShiftCoverNewCoverTime;
                    ShiftResetTimer = Time.time + ShiftCoverResetTime;
                    reason = "enemyNotSeen";
                    return true;
                }
                if (!enemy.Seen && enemy.KnownPlaces.TimeSinceLastKnownUpdated > ShiftCoverTimeSinceEnemyCreated * waitFactor)
                {
                    TimeForNewShift = Time.time + ShiftCoverNewCoverTime;
                    ShiftResetTimer = Time.time + ShiftCoverResetTime;
                    reason = "lastKnownNotUpdated";
                    return true;
                }
            }
            if (enemy == null && Bot.Decision.TimeSinceChangeDecision > ShiftCoverNoEnemyResetTime * waitFactor)
            {
                TimeForNewShift = Time.time + ShiftCoverNewCoverTime;
                ShiftResetTimer = Time.time + ShiftCoverResetTime;
                reason = "timeDecisionMade";
                return true;
            }
        }

        reason = "dontWantTo";
        ShiftResetTimer = -1f;
        return false;
    }

    private bool ContinueShiftCover()
    {
        var CurrentDecision = Bot.Decision.CurrentCombatDecision;
        if (CurrentDecision == ECombatDecision.ShiftCover)
        {
            if (ShiftResetTimer > 0f && ShiftResetTimer < Time.time)
            {
                ShiftResetTimer = -1f;
                return false;
            }
            if (!Bot.Mover.Moving)
            {
                return false;
            }
            if (!ShiftCoverComplete)
            {
                return true;
            }
        }
        return false;
    }

    private bool ShallMoveToEngage(Enemy enemy, out string reason)
    {
        if (enemy.IsVisible)
        {
            reason = "enemyVisible";
            return false;
        }
        if (Bot.Memory.Health.HealthStatus == ETagStatus.Dying)
        {
            reason = "imDying";
            return false;
        }
        if (enemy.KnownPlaces.TimeSinceLastKnownUpdated > MOVE_TO_ENGAGE_MAX_TIME_SINCE_KNOWN)
        {
            reason = "knownTooOld";
            return false;
        }

        bool unreachable = enemy.Path.PathToEnemyStatus != NavMeshPathStatus.PathComplete;
        if (!unreachable && !enemy.IsSniper)
        {
            reason = "canWalkToEnemy";
            return false;
        }

        if (!_firingPositionFinder.Find(enemy))
        {
            reason = "noFiringPosition";
            return false;
        }

        reason = unreachable ? "cantReachEnemy" : "sniperOutOfReach";
        return true;
    }

    private bool shallShootDistantEnemy(Enemy enemy, out string reason)
    {
        if (
            _endShootDistTargetTime > Time.time
            && Bot.Decision.CurrentCombatDecision == ECombatDecision.ShootDistantEnemy
            && Bot.Memory.Health.HealthStatus != ETagStatus.Dying
        )
        {
            reason = "shootingDistantEnemy";
            return true;
        }
        if (
            _nextShootDistTargetTime < Time.time
            && enemy.RealDistance > Bot.Info.FileSettings.Shoot.MaxPointFireDistance
            && enemy.IsVisible
            && enemy.CanShoot
            && (Bot.Memory.Health.HealthStatus == ETagStatus.Healthy || Bot.Memory.Health.HealthStatus == ETagStatus.Injured)
        )
        {
            float timeAdd = 6f * UnityEngine.Random.Range(0.75f, 1.25f);
            _nextShootDistTargetTime = Time.time + timeAdd;
            _endShootDistTargetTime = Time.time + timeAdd / 3f;
            reason = "shootingDistantEnemy";
            return true;
        }
        reason = string.Empty;
        return false;
    }

    private bool shallSearch(Enemy enemy, out string reason)
    {
        bool shallSearch = Bot.Search.Decider.ShallStartSearch(enemy, out SearchReasonsStruct reasons);
        DebugSearchReasons = reasons;
        DebugShallSearch = shallSearch;
        if (shallSearch)
        {
            reason = "wantToSearch";
        }
        else
        {
            reason = "cantSearch";
        }
        return shallSearch;
    }

    private bool shallStandAndShoot(Enemy enemy, out string reason, EnemyList KnownEnemies)
    {
        if (!enemy.IsVisible)
        {
            reason = "cantSeeEnemy";
            return false;
        }
        if (!enemy.CanShoot)
        {
            reason = "cantShootEnemy";
            return false;
        }
        if (BotOwner.WeaponManager?.HaveBullets == false)
        {
            reason = "noBullets";
            return false;
        }
        if (enemy.RealDistance > Bot.Info.WeaponInfo.EffectiveWeaponDistance * 1.25f)
        {
            reason = "outOfRange";
            return false;
        }
        if (enemy.IsZombie)
        {
            bool hasShooterContact = false;
            foreach (var knownEnemy in KnownEnemies)
            {
                if (knownEnemy?.IsZombie != true)
                {
                    hasShooterContact = true;
                }
            }
            if (!hasShooterContact)
            {
                reason = "shootZombie";
                return true;
            }
        }
        bool searchingForEnemy = enemy.Events.OnSearch.Value;
        float holdGroundInterval = Bot.Info.HoldGroundDelay;
        if (searchingForEnemy)
        {
            if (_holdGroundSighting != enemy.Vision.VisibleStartTime)
            {
                _holdGroundSighting = enemy.Vision.VisibleStartTime;
                _holdGroundRoll = UnityEngine.Random.Range(0.66f, 1.33f);
            }
            holdGroundInterval = Mathf.Max(holdGroundInterval, 0.5f) * _holdGroundRoll;
        }
        if (holdGroundInterval <= 0.0f)
        {
            reason = "wontHoldGround";
            return false;
        }

        if (!enemy.EnemyLookingAtMe)
        {
            reason = "enemyNotLooking";
            return true;
        }

        float visibleFor = Time.time - enemy.Vision.VisibleStartTime;
        if (visibleFor > holdGroundInterval)
        {
            reason = "visibleTooLong";
            return false;
        }

        if (visibleFor < holdGroundInterval / 1.5f)
        {
            reason = "holdingFromTime";
            return true;
        }
        else if (Bot.Cover.CheckLimbsForCover(enemy))
        {
            reason = "holdingHaveSomeCover";
            return true;
        }
        reason = "outOfTime";
        return false;
    }

    private CoverSettings CoverSettings
    {
        get { return SAINPlugin.LoadedPreset.GlobalSettings.General.Cover; }
    }

    private float ShiftCoverChangeDecisionTime
    {
        get { return CoverSettings.ShiftCoverChangeDecisionTime; }
    }

    private float ShiftCoverTimeSinceSeen
    {
        get { return CoverSettings.ShiftCoverTimeSinceSeen; }
    }

    private float ShiftCoverTimeSinceEnemyCreated
    {
        get { return CoverSettings.ShiftCoverTimeSinceEnemyCreated; }
    }

    private float ShiftCoverNoEnemyResetTime
    {
        get { return CoverSettings.ShiftCoverNoEnemyResetTime; }
    }

    private float ShiftCoverNewCoverTime
    {
        get { return CoverSettings.ShiftCoverNewCoverTime; }
    }

    private float ShiftCoverResetTime
    {
        get { return CoverSettings.ShiftCoverResetTime; }
    }

    private float _nextShootDistTargetTime;
    private float _endShootDistTargetTime;
    private float TimeForNewShift;
    private float ShiftResetTimer;
    private float _holdGroundSighting = -1f;
    private float _holdGroundRoll = 1f;
}
