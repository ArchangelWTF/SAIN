global using EFTMath = MyExtensions;
using BepInEx;
using BepInEx.Configuration;
#if SPT5_IL2CPP
using BepInEx.Unity.IL2CPP;
using BepInEx.Unity.IL2CPP.Configuration;
using Il2CppInterop.Runtime.Injection;
#endif
using SAIN.Components.BotController;
using SAIN.Editor;
using SAIN.Helpers;
using SAIN.Plugin;
using SAIN.Preset;
using SAIN.Preset.Server;
using SAIN.Preset.Shared;
using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.GlobalSettings.Categories.General;
using UnityEngine;
using static SAIN.AssemblyInfoClass;

namespace SAIN;

[BepInPlugin(SAINGUID, SAINName, SAINVersionInfo.SAINVersion)]
[BepInDependency(BigBrainGUID, BigBrainVersion)]
#if SPT5_IL2CPP
[BepInDependency("com.sptushonka.core", "5.0.0")]
[BepInDependency("xyz.drakia.waypoints", "1.9.0")]
#endif
[BepInProcess(EscapeFromTarkov)]
[BepInIncompatibility("com.dvize.BushNoESP")]
[BepInIncompatibility("com.dvize.NoGrenadeESP")]
#if SPT5_IL2CPP
public class SAINPlugin : BasePlugin
#else
public class SAINPlugin : BaseUnityPlugin
#endif
{
    private PatchManager _patchManager;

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

#if SPT5_IL2CPP
    public override void Load()
    {
        if (!Initialize())
            return;

        ClassInjector.RegisterTypeInIl2Cpp<SainLifecycle>();
        AddComponent<SainLifecycle>().Plugin = this;
    }

    private static void RegisterComponents()
    {
        // Unity's generated AddComponent<T> does not register managed components.
        // CoverFinder's static constructor reads the loaded preset. Register after
        // preset initialization but before installing any raid Harmony callbacks.
        ClassInjector.RegisterTypeInIl2Cpp<Components.GameWorldComponent>();
        ClassInjector.RegisterTypeInIl2Cpp<Components.BotManagerComponent>();
        ClassInjector.RegisterTypeInIl2Cpp<Components.PlayerComponentSpace.PlayerComponent>();
        ClassInjector.RegisterTypeInIl2Cpp<Components.BotComponent>();
        ClassInjector.RegisterTypeInIl2Cpp<Components.CoverFinder.CoverFinderComponent>();
        ClassInjector.RegisterTypeInIl2Cpp<Components.Extract.ExtractFinderComponent>();
        ClassInjector.RegisterTypeInIl2Cpp<SAINComponent.Classes.WeaponFunction.GrenadeVelocityTracker>();
    }
#else
    public void Awake() => Initialize();
#endif

    private bool Initialize()
    {
        _patchManager = new(this, true);

        if (!PresetHandler.Init() || !EFTCoreSettings.Load())
        {
#if SPT5_IL2CPP
            Log.LogError(
#else
            Logger.LogError(
#endif
                "[SAIN] Startup aborted: could not load the presets and core overrides from the SAIN server mod, re-install SAIN correctly and restart."
            );

            return false;
        }
        BotSpawnController.LoadExclusionList();
        BindConfigs();
#if SPT5_IL2CPP
        RegisterComponents();
#endif
        _patchManager.EnablePatches();
        BigBrainHandler.Init();
        return true;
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
        SAINEditor.Init();
    }

    public void OnDestroy()
    {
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
