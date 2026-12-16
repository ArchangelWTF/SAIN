global using EFTMath = MyExtensions;
using System;
using System.IO;
using BepInEx;
using SAIN.Burst;
using SAIN.Components;
using SAIN.Components.BotController;
using SAIN.Editor;
using SAIN.Helpers;
using SAIN.Plugin;
using SAIN.Preset;
using SAIN.Preset.Server;
using SAIN.Preset.Shared;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.GlobalSettings.Categories.General;
using SAIN.SAINComponent.Classes.Decision;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.Classes.Info;
using SAIN.SAINComponent.Classes.Tactics;
using SAIN.SAINComponent.Classes.WeaponFunction;
using SPT.Reflection.Patching;
using static SAIN.AssemblyInfoClass;

namespace SAIN;

[BepInPlugin(SAINGUID, SAINName, SAINVersionInfo.SAINVersion)]
[BepInDependency(BigBrainGUID, BigBrainVersion)]
[BepInDependency(FikaGUID, BepInDependency.DependencyFlags.SoftDependency)]
//[BepInDependency(SPTGUID, SPTVersion)]
[BepInProcess(EscapeFromTarkov)]
[BepInIncompatibility("com.dvize.BushNoESP")]
[BepInIncompatibility("com.dvize.NoGrenadeESP")]
public partial class SAINPlugin : BaseUnityPlugin
{
    private readonly Interop.EmbeddedFika _fika = new();
    private PatchManager _patchManager;
    private bool _initialized;
    internal static bool NativeStartupComplete { get; private set; }

    public static DebugSettings DebugSettings
    {
        get { return LoadedPreset.GlobalSettings.General.Debug; }
    }

    public static bool DebugMode
    {
        get { return DebugSettings.Logs.GlobalDebugMode; }
    }

    public static bool ProfilingMode
    {
        get { return DebugSettings.Logs.GlobalProfilingToggle; }
    }

    public static bool DrawDebugGizmos
    {
        get { return DebugSettings.Gizmos.DrawDebugGizmos; }
    }

    public static PresetEditorDefaults EditorDefaults
    {
        get { return PresetHandler.EditorDefaults; }
    }

    public static ECombatDecision ForceSoloDecision = ECombatDecision.None;

    public static ESquadDecision ForceSquadDecision = ESquadDecision.None;

    public static ESelfActionType ForceSelfDecision = ESelfActionType.None;

    public void Awake()
    {
        _startupStep = "patch-manager";
        try
        {
            InitializeClient();
        }
        catch (Exception ex)
        {
            ReportStartup("startup-incomplete", ex.GetBaseException().GetType().Name);
            throw;
        }
    }

    private void LoadBurstLibrary()
    {
        EBurstLoadResult result = BurstBootstrap.Load(Path.GetDirectoryName(Info.Location));
        if (result == EBurstLoadResult.Compiled)
        {
            Logger.LogInfo("[SAIN] Burst library loaded");
        }
        else
        {
            Logger.LogWarning($"[SAIN] Burst jobs will run as managed code: {result}");
        }
    }

    private void InitializeClient()
    {
        _startupStep = "burst-library";
        LoadBurstLibrary();
        _startupStep = "patch-manager";
        _patchManager = new(this, true);

        _startupStep = "presets";
        bool loaded = PresetHandler.Init();
        if (loaded)
        {
            _startupStep = "core-settings";
            loaded = EFTCoreSettings.Load();
        }
        if (!loaded)
        {
            Logger.LogError(
                "[SAIN] Startup aborted: could not load the presets and core overrides from the SAIN server mod, re-install SAIN correctly and restart."
            );

            ReportStartup("startup-incomplete", "Configuration unavailable");
            return;
        }
        _startupStep = "bot-exclusions";
        BotSpawnController.LoadExclusionList();
        _startupStep = "patches";
        _patchManager.EnablePatches();
        _startupStep = "brain-layers";
        BigBrainHandler.Init();
        _initialized = true;
        _startupStep = "complete";
    }

    public static SAINPresetClass LoadedPreset
    {
        get { return PresetHandler.LoadedPreset; }
    }

    public void Update()
    {
        UpdateWebUiShortcut();
        PresetSyncWebSocket.Resync();

        _fika.Update();
        ModDetection.ManualUpdate();
        DebugGizmos.ManualUpdate();
    }

    public void Start()
    {
        // All plugin instances now exist. A consumer querying us from its Awake must
        // not freeze optional-provider discovery while BepInEx is still loading mods.
        BindWebUiShortcut();
        NativeStartupComplete = _initialized;
        string provider = Interop.SAINExternal.GetTacticalProvider();
        if (NativeStartupComplete && provider == "native")
        {
            Interop.GasIntegration.Start();
        }
        Logger.LogInfo($"[SAIN] Tactical provider: {provider}, module {typeof(SAINPlugin).Module.ModuleVersionId}");
        ReportStartup(provider, null);
        if (NativeStartupComplete)
        {
            var plugins = BepInEx.Bootstrap.Chainloader.PluginInfos;
            _fika.Start(plugins.ContainsKey(FikaGUID), plugins.ContainsKey("me.sol.sain.fika.doors"), Logger);
            StartCoroutine(
                ClientWarmup.Prepare(
                    [
                        typeof(BotComponent),
                        typeof(SAINBotInfoClass),
                        typeof(BotWeaponInfoClass),
                        typeof(BotLightController),
                        typeof(Enemy),
                        typeof(SAINEnemyController),
                        typeof(EnemyVisionClass),
                        typeof(BotDecisionManager),
                        typeof(Patches.Vision.VisionSpeedPatch),
                        typeof(Patches.GameWorld.ActivateBotComponentPatch),
                        typeof(VisionRaycastJob),
                        typeof(Patches.Shoot.RateOfFire.BotShootPatch),
                        typeof(Layers.BotAction),
                        typeof(SAINComponent.Classes.Mover.SAINMoverClass),
                        typeof(ContactManeuvers),
                        typeof(SelfActionDecisionClass),
                        typeof(SquadDecisionClass),
                        typeof(Layers.AfterContactRecovery),
                        typeof(Components.Extract.ExtractPositionFinder),
                        typeof(Components.CoverFinder.CoverFinderComponent),
                        typeof(EnemyDecisionClass),
                        typeof(CombatRanking),
                        typeof(CombatUtilityScores),
                        typeof(SquadCombatClass),
                        typeof(DoorTacticClass),
                    ],
                    ex => Logger.LogWarning("SAIN will compile remaining methods on first use. " + ex.Message)
                )
            );
        }
    }

    public void OnDestroy()
    {
        _fika.Dispose();
        Interop.GasIntegration.Stop();
        NativeStartupComplete = false;
        PresetSyncWebSocket.Instance?.Close();
    }
}
