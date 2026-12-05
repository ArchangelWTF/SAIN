global using EFTMath = MyExtensions;
using BepInEx;
using BepInEx.Configuration;
using System;
using SAIN.Components.BotController;
using SAIN.Editor;
using SAIN.Helpers;
using SAIN.Plugin;
using SAIN.Preset;
using SAIN.Preset.Server;
using SAIN.Preset.Shared;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.GlobalSettings.Categories.General;
using SPT.Reflection.Patching;
using UnityEngine;
using static SAIN.AssemblyInfoClass;

namespace SAIN;

[BepInPlugin(SAINGUID, SAINName, SAINVersionInfo.SAINVersion)]
[BepInDependency(BigBrainGUID, BigBrainVersion)]
//[BepInDependency(SPTGUID, SPTVersion)]
[BepInProcess(EscapeFromTarkov)]
[BepInIncompatibility("com.dvize.BushNoESP")]
[BepInIncompatibility("com.dvize.NoGrenadeESP")]
public partial class SAINPlugin : BaseUnityPlugin
{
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

    private void InitializeClient()
    {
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
        _startupStep = "client-configuration";
        BindConfigs();
        _startupStep = "patches";
        _patchManager.EnablePatches();
        _startupStep = "brain-layers";
        BigBrainHandler.Init();
        _initialized = true;
        _startupStep = "complete";
    }

    private void BindConfigs()
    {
        string category = "SAIN Editor";
        OpenEditorButton = Config.Bind(category, "Open Editor", false, "Opens the Editor on press");
        OpenEditorConfigEntry = Config.Bind(
            category,
            "Open Editor Shortcut",
            new KeyboardShortcut(KeyCode.F6),
            "The keyboard shortcut that toggles editor"
        );
    }

    public static ConfigEntry<bool> OpenEditorButton { get; private set; }

    public static ConfigEntry<KeyboardShortcut> OpenEditorConfigEntry { get; private set; }

    public static SAINPresetClass LoadedPreset
    {
        get { return PresetHandler.LoadedPreset; }
    }

    public void Update()
    {
        PresetSyncWebSocket.Resync();

        ModDetection.ManualUpdate();
        SAINEditor.ManualUpdate();
        DebugGizmos.ManualUpdate();
    }

    public void Start()
    {
        // All plugin instances now exist. A consumer querying us from its Awake must
        // not freeze optional-provider discovery while BepInEx is still loading mods.
        NativeStartupComplete = _initialized;
        string provider = Interop.SAINExternal.GetTacticalProvider();
        if (NativeStartupComplete && provider == "native") Interop.GasIntegration.Start();
        Logger.LogInfo($"[SAIN] Tactical provider: {provider}, module {typeof(SAINPlugin).Module.ModuleVersionId}");
        ReportStartup(provider, null);
        SAINEditor.Init();
    }

    public void OnDestroy()
    {
        Interop.GasIntegration.Stop();
        NativeStartupComplete = false;
        PresetSyncWebSocket.Instance?.Close();
    }

    public void LateUpdate()
    {
        SAINEditor.LateUpdate();
    }

    public void OnGUI()
    {
        SAINEditor.OnGUI();
    }
}
