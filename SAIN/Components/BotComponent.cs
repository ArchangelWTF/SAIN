using System;
using System.Collections.Generic;
using EFT;
using SAIN.Classes.Bot.Search;
using SAIN.Classes.Bot.Sense.Hearing;
using SAIN.Components.PlayerComponentSpace;
using SAIN.Layers;
using SAIN.Models.Enums;
using SAIN.Preset.GlobalSettings.Categories;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.GlobalSettings;
using SAIN.SAINComponent.Classes;
using SAIN.SAINComponent.Classes.Debug;
using SAIN.SAINComponent.Classes.Decision;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.Classes.Info;
using SAIN.SAINComponent.Classes.Memory;
using SAIN.SAINComponent.Classes.Mover;
using SAIN.SAINComponent.Classes.Sense;
using SAIN.SAINComponent.Classes.Tactics;
using SAIN.SAINComponent.Classes.Talk;
using SAIN.SAINComponent.Classes.WeaponFunction;
using UnityEngine;

namespace SAIN.Components;

public partial class BotComponent : BotComponentBase, ISPlayer
{
    public Vector3 NavMeshPosition
    {
        get { return Transform.NavData.Position; }
    }

    public float GetDistanceToPlayer(string ProfileId)
    {
        return PlayerComponent.GetDistanceToPlayer(ProfileId);
    }

    public bool IsPlayerInRange(string ProfileId, float maxDistance, out float playerDistance)
    {
        return PlayerComponent.IsPlayerInRange(ProfileId, maxDistance, out playerDistance);
    }

    public void ActivateIfBotActive(BotOwner botOwner)
    {
        if (botOwner.BotState == EBotState.Active)
        {
            Activate(botOwner);
        }
    }

    public void Activate(BotOwner botOwner)
    {
        if (_activated)
        {
            return;
        }
        var playerComponent = botOwner.GetComponent<PlayerComponent>();
        if (playerComponent == null)
        {
#if DEBUG
            Logger.LogError("Person Null");
#endif
            return;
        }
        if (botOwner.BotState == EBotState.Active)
        {
            if (InitializeBot(playerComponent, botOwner))
            {
                _activated = true;
                OnBotActivated?.Invoke(this);
                return;
            }
            Dispose();
        }
    }

    public IBotAction CurrentAction
    {
        get { return BotActivation.CurrentAction; }
    }

    public bool IsInCombat
    {
        get { return BotActivation.BotInCombat; }
    }

    private bool _activated;

    public event Action<BotComponent> OnBotActivated;

    public bool IsCheater { get; private set; }

    public bool BotActive
    {
        get { return BotActivation.BotActive; }
    }

    public bool BotInStandBy
    {
        get { return BotActivation.BotInStandBy; }
    }

    public AILimitSetting CurrentAILimit
    {
        get { return AILimit.CurrentAILimit; }
    }

    public bool HasEnemy
    {
        get { return Enemy.IsEnemyActive(EnemyController.GoalEnemy); }
    }

    public Enemy GoalEnemy
    {
        get { return HasEnemy ? EnemyController.GoalEnemy : null; }
    }

    public BotGlobalEventsClass GlobalEvents { get; private set; }
    public SAINShootData Shoot { get; private set; }
    public BotWeightManagement WeightManagement { get; private set; }
    public SAINBotMedicalClass Medical { get; private set; }
    public SAINActivationClass BotActivation { get; private set; }
    public DoorTacticClass DoorTactic { get; private set; }
    internal SquadCombatClass SquadCombat { get; private set; }
    internal TacticalActionSample RecentTactic { get; } = new();
    public event System.Action<string, string> TacticalManeuverExecuted;

    internal void OnTacticalManeuver(string feature, string stage)
    {
        RecentTactic.Observe(feature, stage, UnityEngine.Time.time);
        GameWorldComponent.Instance?.TacticalJournal.Record(this, "maneuver", stage, feature, feature: feature);
        _replay?.Maneuver(feature, stage);
        TacticalManeuverExecuted?.Invoke(feature, stage);
    }

    public event System.Action<string, bool, float, float> LocalExposureSampled;

    internal void OnLocalExposure(string target, bool ai, float local, float factor)
    {
        LocalExposureSampled?.Invoke(target, ai, local, factor);
    }

    internal ContactManeuvers ContactMotion { get; private set; }

    internal ContactManeuvers ActiveContactMotion()
    {
        if (!TacticalRoleScope.Supports(this) || !TacticalIntegration.Allows(this))
        {
            return null;
        }
        return ContactMotion ??= new ContactManeuvers(this);
    }

    public DoorOpener DoorOpener { get; private set; }
    public ManualShootClass ManualShoot { get; private set; }
    public BotFlashedClass Flashed { get; private set; }
    public CurrentTargetClass CurrentTarget { get; private set; }
    public BotBackpackDropClass BackpackDropper { get; private set; }
    public BotLightController BotLight { get; private set; }
    public SAINBotSpaceAwareness SpaceAwareness { get; private set; }
    public AimDownSightsController AimDownSightsController { get; private set; }
    public SAINAILimit AILimit { get; private set; }
    public SAINBotSuppressClass Suppression { get; private set; }
    public SAINVaultClass Vault { get; private set; }
    public SearchClass Search { get; private set; }
    public SAINMemoryClass Memory { get; private set; }
    public SAINEnemyController EnemyController { get; private set; }
    public SAINFriendlyFireClass FriendlyFire { get; private set; }
    public SAINVisionClass Vision { get; private set; }
    public SAINMoverClass Mover { get; private set; }
    public SAINBotUnstuckClass BotStuck { get; private set; }
    public HearingSensor Hearing { get; private set; }
    public SAINBotTalkClass Talk { get; private set; }
    public SAINDecisionClass Decision { get; private set; }
    public SAINCoverClass Cover { get; private set; }
    public SAINBotInfoClass Info { get; private set; }
    public BotSquadContainer Squad { get; private set; }
    public SAINSelfActionClass SelfActions { get; private set; }
    public BotGrenadeManager Grenade { get; private set; }
    public SAINSteeringClass Steering { get; private set; }
    public AimClass Aim { get; private set; }

    public bool IsDead
    {
        get { return Player?.HealthController?.IsAlive != true; }
    }

    public bool GameEnding
    {
        get { return BotActivation.GameEnding; }
    }

    public bool SAINLayersActive
    {
        get { return BotActivation.SAINLayersActive; }
    }

    public float DistanceToAimTarget
    {
        get
        {
            //if (BotOwner.AimingManager.CurrentAiming != null)
            //{
            //    return BotOwner.AimingManager.CurrentAiming.LastDist2Target;
            //}
            if (EnemyController.GoalEnemy != null)
            {
                return EnemyController.GoalEnemy.KnownPlaces.BotDistanceFromLastKnown;
            }
            return float.MaxValue;
        }
    }

    public float LastCheckVisibleTime;

    public ESAINLayer ActiveLayer
    {
        get { return BotActivation.ActiveLayer; }
        set { BotActivation.SetActiveLayer(value); }
    }

    public void ManualUpdate(float currentTime, float deltaTime)
    {
        BotOwner botOwner = BotOwner;
        if (botOwner != null)
        {
            Player player = botOwner.GetPlayer;
            if (player != null)
            {
                TickClassGroup(_alwaysTickClasses, currentTime);
                SampleTacticalParticipation(currentTime);

                bool active = BotActive;
                SyncReplay(active);
                SyncJournalObservers(active);
                if (active)
                {
                    if (!_appliedSpawnTactics && currentTime >= _nextSpawnPresetCheck)
                    {
                        var preset = SAINPlugin.LoadedPreset;
                        _nextSpawnPresetCheck = currentTime + 2f;
                        if (preset != null && Info.FileSettings != null && TacticalRoleScope.OwnsNativeCorrections(this))
                        {
                            Talk.EnemyTalk.ApplyCurrentPreset(preset);
                            Grenade.GrenadeThrowDecider.ApplyCurrentPreset(preset);
                            _appliedSpawnTactics = true;
                        }
                    }
                    TickClassGroup(_tickWhenActiveClasses, currentTime);
                }

                bool inStandBy = !active || BotInStandBy;
                if (!inStandBy)
                {
                    TickClassGroup(_tickWhenNoSleepClasses, currentTime);
                    HandleDumbShit();
                }

                bool inCombat = active && !inStandBy && SAINLayersActive && GoalEnemy != null;
                BotActivation.SetInCombat(inCombat);
                if (inCombat)
                {
                    TickClassGroup(_tickWhenCombatClasses, currentTime);
                }
                _replay?.Sample();
                var journal = DiagnosticJournal;
                if (inCombat && ContactMotion != null && journal?.Sample(ProfileId, "contact-maneuvers", 2f) == true)
                {
                    ContactMotion.RecordDiagnostics(journal);
                }
            }
        }
    }

    private bool _appliedSpawnTactics;
    private float _nextSpawnPresetCheck;
    private FaultIsolation _moduleFaults;
    private static readonly FaultIsolationConfig _faultDefaults = new();

    private void TickClassGroup(List<IBotClass> List, float CurrentTime)
    {
        for (int i = 0; i < List.Count; i++)
        {
            var module = List[i];
            if (module == null)
            {
                continue;
            }
            if (_moduleFaults != null && !_moduleFaults.Ready(this, module.GetType().Name, CurrentTime, out _))
            {
                continue;
            }
            try
            {
                module.ManualUpdate();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException && ex is not StackOverflowException)
            {
                var name = module.GetType().Name;
                bool cleanupFailed = false;
                try
                {
                    if (ReferenceEquals(module, DoorTactic))
                    {
                        DoorTactic.ReleaseOwnership();
                    }
                    else if (ReferenceEquals(module, SquadCombat))
                    {
                        SquadCombat.End("moduleFault");
                    }
                    else if (ReferenceEquals(module, DoorOpener))
                    {
                        DoorOpener.ResetTacticalTransit();
                    }
                    else if (ReferenceEquals(module, Decision))
                    {
                        Decision.EnemyDecisions.ResetTacticalState();
                    }
                    else if (ReferenceEquals(module, ManualShoot))
                    {
                        ManualShoot.Reset();
                    }
                    else if (ReferenceEquals(module, Mover) && Mover.ActivePath?.NavMeshPath is { } route)
                    {
                        Mover.CancelTacticalRoute(route);
                    }
                }
                catch (Exception cleanup) when (cleanup is not OutOfMemoryException && cleanup is not StackOverflowException)
                {
                    cleanupFailed = true;
                }
                _moduleFaults ??= new FaultIsolation();
                var fault = _moduleFaults.Fail(this, name, "ManualUpdate", ex, CurrentTime, _faultDefaults, cleanupFailed);
                GameWorldComponent.Instance?.TacticalJournal.Fault(this, fault);
                Logger.LogWarning($"[{ProfileId}] {name} {fault.State}: {ex}");
            }
        }
    }

    public bool InitializeBot(PlayerComponent playerComponent, BotOwner botOwner)
    {
        base.Init(playerComponent, botOwner);
        if (!CreateClasses())
        {
            return false;
        }
        if (!AddToSquad())
        {
            return false;
        }
        if (!InitClasses())
        {
            return false;
        }
        if (!FinishInit(playerComponent))
        {
            return false;
        }
        return true;
    }

    private bool CreateClasses()
    {
        try
        {
            // Must be first, other classes use it
            Info = new SAINBotInfoClass(this);

            Squad = new BotSquadContainer(this);
            GlobalEvents = new BotGlobalEventsClass(this);
            Shoot = new SAINShootData(this);
            WeightManagement = new BotWeightManagement(this);
            Memory = new SAINMemoryClass(this);
            BotStuck = new SAINBotUnstuckClass(this);
            Hearing = new HearingSensor(this);
            Talk = new SAINBotTalkClass(this);
            Decision = new SAINDecisionClass(this);
            Cover = new SAINCoverClass(this);
            SelfActions = new SAINSelfActionClass(this);
            Steering = new SAINSteeringClass(this);
            Grenade = new BotGrenadeManager(this);
            Mover = new SAINMoverClass(this);
            EnemyController = new SAINEnemyController(this);
            FriendlyFire = new SAINFriendlyFireClass(this);
            Vision = new SAINVisionClass(this);
            Search = new SearchClass(this);
            Vault = new SAINVaultClass(this);
            Suppression = new SAINBotSuppressClass(this);
            AILimit = new SAINAILimit(this);
            AimDownSightsController = new AimDownSightsController(this);
            SpaceAwareness = new SAINBotSpaceAwareness(this);
            DoorOpener = new DoorOpener(this);
            DoorTactic = new DoorTacticClass(this);
            SquadCombat = new SquadCombatClass(this);
            Medical = new SAINBotMedicalClass(this);
            BotLight = new BotLightController(this);
            BackpackDropper = new BotBackpackDropClass(this);
            CurrentTarget = new CurrentTargetClass(this);
            ManualShoot = new ManualShootClass(this);
            Flashed = new BotFlashedClass(this);
            BotActivation = new SAINActivationClass(this);
            Aim = new AimClass(this);
        }
        catch (Exception ex)
        {
            Logger.LogError($"Error When Creating Classes, Disposing... : {ex}");
            return false;
        }
        return true;
    }

    public void AddBotClass(IBotClass Class)
    {
        if (Class == null)
        {
            Logger.LogError($"Bot Class of is null, cannot add it to list!");
            return;
        }
        _botClasses.Add(Class);
    }

    public void AddBotTickClass(IBotClass Class)
    {
        if (Class.CanEverTick)
        {
            switch (Class.TickRequirement)
            {
                case ESAINTickState.AlwaysUpdate:
                    _alwaysTickClasses.Add(Class);
                    break;

                case ESAINTickState.OnlyBotActive:
                    _tickWhenActiveClasses.Add(Class);
                    break;

                case ESAINTickState.OnlyNoSleep:
                    _tickWhenNoSleepClasses.Add(Class);
                    break;

                case ESAINTickState.OnlyBotInCombat:
                    _tickWhenCombatClasses.Add(Class);
                    break;

                default:
                    break;
            }
        }
    }

    private bool AddToSquad()
    {
        try
        {
            Squad.SquadInfo.AddMember(this);
        }
        catch (Exception ex)
        {
            Logger.LogError($"Error adding member to squad!: {ex}");
            return false;
        }
        return true;
    }

    private bool InitClasses()
    {
        foreach (var botClass in _botClasses)
        {
            try
            {
                botClass.Init();
            }
            catch (Exception ex)
            {
                Logger.LogError($"Error When Initializing Class [{botClass}], Disposing... : {ex}");
                return false;
            }
        }
        return true;
    }

    private bool FinishInit(PlayerComponent playerComponent)
    {
        try
        {
            if (!VerifyBrain(playerComponent))
            {
                Logger.LogError("Init SAIN ERROR, Disposing...");
                return false;
            }

            try
            {
                BotOwner.LookSensor.MaxShootDist = float.MaxValue;
                if (BotOwner.AIData is AIData aiData)
                {
                    aiData.IsNoOffsetShooting = false;
                }
            }
            catch (Exception ex)
            {
                Logger.LogError($"Error setting MaxShootDist during init, but continuing with initialization...: {ex}");
            }

            try
            {
                var settings = GlobalSettingsClass.Instance.General.Jokes;
                if (
                    settings.RandomCheaters
                    && (
                        EFTMath.RandomBool(settings.RandomCheaterChance)
                        || Player.Profile.Nickname.Contains("solarint", StringComparison.OrdinalIgnoreCase)
                    )
                )
                {
                    IsCheater = true;
                }
            }
            catch (Exception ex)
            {
                Logger.LogWarning(
                    $"Error when initializing dumb shit for this bot, continuing anyways since its some dumb shit. Error: {ex}"
                );
            }
        }
        catch (Exception ex)
        {
            Logger.LogError($"Error When Finishing Bot Initialization, Disposing... : {ex}");
            return false;
        }
        return true;
    }

    private bool VerifyBrain(PlayerComponent playerComp)
    {
        if (Info.Profile.IsBoss)
        {
            return true;
        }

        string assignedBrainName = playerComp.BotOwner?.Brain?.BaseBrain?.ShortName();

        if (Info.Profile.IsPMC)
        {
            return IsAssignedBrainAllowed(assignedBrainName, AIBrains.AllowedPMCBrains, "PMC");
        }

        if (Info.Profile.IsPlayerScav)
        {
            return IsAssignedBrainAllowed(assignedBrainName, AIBrains.AllowedPlayerScavBrains, "PlayerScav", false);
        }

        if (Info.Profile.IsScav)
        {
            return IsAssignedBrainAllowed(assignedBrainName, AIBrains.AllowedScavBrains, "Scav");
        }

        return true;
    }

    private bool IsAssignedBrainAllowed(
        string assignedBrainName,
        IReadOnlyCollection<string> allowedBrainNames,
        string botCategory,
        bool notify = true
    )
    {
        foreach (string allowedBrainName in allowedBrainNames)
        {
            if (allowedBrainName == assignedBrainName)
            {
                return true;
            }
        }

        string message =
            $"{BotOwner.name} is a {botCategory} but does not have any of these BaseBrains: ${string.Join(", ", allowedBrainNames)}! Current Brain Assignment: [{assignedBrainName}] : Destroying SAIN for this bot...";

        if (notify)
        {
            Logger.LogAndNotifyError(message);
        }
        else
        {
            Logger.LogError(message);
        }

        return false;
    }

    private void OnDisable()
    {
        ChangeTacticalOwner("inactive");
        BotActivation?.SetActive(false);
        StopAllCoroutines();
    }

    private void HandleDumbShit()
    {
        if (IsCheater)
        {
            if (_defaultMoveSpeed == 0)
            {
                _defaultMoveSpeed = Player.MovementContext.MaxSpeed;
                _defaultSprintSpeed = Player.MovementContext.SprintSpeed;
            }
            Player.Grounder.enabled = GoalEnemy == null;
            if (GoalEnemy != null)
            {
                Player.MovementContext.SetCharacterMovementSpeed(350, true);
                Player.MovementContext.SprintSpeed = 50f;
                Player.ChangeSpeed(100f);
                Player.UpdateSpeedLimit(100f, Player.ESpeedLimit.SurfaceNormal);
                Player.MovementContext.ChangeSpeedLimit(100f, Player.ESpeedLimit.SurfaceNormal);
                BotOwner.SetTargetMoveSpeed(100f);
            }
            else
            {
                Player.MovementContext.SetCharacterMovementSpeed(_defaultMoveSpeed, false);
                Player.MovementContext.SprintSpeed = _defaultSprintSpeed;
            }
        }
    }

    public override void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        StopJournalObservers();
        StopReplay();
        DetachTacticalParticipation();
        base.Dispose();
        BotActivation?.SetActive(false);
        StopAllCoroutines();

        foreach (var botClass in _botClasses)
        {
            try
            {
                botClass.Dispose();
            }
            catch (Exception ex)
            {
                Logger.LogError($"Dispose Class [{botClass}] Error: {ex}");
            }
        }

        if (BotOwner != null)
        {
            BotOwner.OnBotStateChange -= ResetBot;
        }

        Destroy(this);
    }

    private void ResetBot(EBotState state)
    {
        Decision.ResetDecisions(false);
    }

    /// <summary>
    /// All Bot Component classes.
    /// </summary>
    private readonly List<IBotClass> _botClasses = [];

    /// <summary>
    /// Bot classes that should tick no matter what.
    /// </summary>
    private readonly List<IBotClass> _alwaysTickClasses = [];

    /// <summary>
    /// Bot classes that should tick when a bot is active.
    /// </summary>
    private readonly List<IBotClass> _tickWhenActiveClasses = [];

    /// <summary>
    /// Bot classes that should tick when a bot not sleeping.
    /// </summary>
    private readonly List<IBotClass> _tickWhenNoSleepClasses = [];

    /// <summary>
    /// Bot classes that should tick when a bot is in combat.
    /// </summary>
    private readonly List<IBotClass> _tickWhenCombatClasses = [];

    private float _defaultMoveSpeed;
    private float _defaultSprintSpeed;
}
