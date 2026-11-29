using System;
using BepInEx;
#if SPT5_IL2CPP
using SPTushonka.Reflection.Commands;
#else
using EFT.Console.Core;
#endif
using EFT.UI;
using SAIN.Editor.Util;
using SAIN.Plugin;
using SAIN.Preset;
using SAIN.Preset.Shared;
using UnityEngine;
using static SAIN.Editor.RectLayout;
using static SAIN.Editor.SAINLayout;
using static SAIN.Editor.Sounds;
using ColorsClass = SAIN.Editor.Util.ColorsClass;

namespace SAIN.Editor;

public static class SAINEditor
{
    public static void Init()
    {
#if SPT5_IL2CPP
        ConsoleCommandRegistry.RegisterCommandGroup(typeof(SAINEditor));
#else
        ConsoleScreen.Processor.RegisterCommand("saineditor", new Action(ToggleGUI));
#endif
        CursorSettings.InitCursor();
    }

    public static bool AdvancedBotConfigs
    {
        get { return PresetHandler.EditorDefaults.AdvancedBotConfigs; }
    }

#if SPT5_IL2CPP
    [ConsoleCommand("saineditor", description: "Toggle SAIN GUI Editor")]
    public static void ToggleGUI()
#else
    [ConsoleCommand("Toggle SAIN GUI Editor")]
    private static void ToggleGUI()
#endif
    {
        if (!DisplayingWindow && !PresetHandler.CanEditCurrentPreset)
        {
            return;
        }
        DisplayingWindow = !DisplayingWindow;
    }

    private static float CheckKeyLimiter;
    public static bool ShiftKeyPressed;
    public static bool CtrlKeyPressed;
    private static bool ToggleKeyPressed;
    private static bool EscapeKeyPressed;

    private static void CheckKeys()
    {
        if (CheckKeyLimiter < Time.time)
        {
            CheckKeyLimiter = Time.time + 0.1f;
            ShiftKeyPressed = Input.GetKey(KeyCode.LeftShift);
            CtrlKeyPressed = Input.GetKey(KeyCode.LeftControl);
            ToggleKeyPressed = Input.GetKeyDown(SAINPlugin.OpenEditorConfigEntry.Value.MainKey);
            EscapeKeyPressed = Input.GetKeyDown(KeyCode.Escape);
        }
    }

    public static void ManualUpdate()
    {
        // If the server locks editing (forced default, presets off, or access revoked) while the panel is open, close it.
        if (DisplayingWindow && !PresetHandler.CanEditCurrentPreset)
        {
            DisplayingWindow = false;
        }

        if (DisplayingWindow)
        {
            CursorSettings.SetUnlockCursor(0, true);
            MouseFunctions.Update();
        }
        else
        {
            CheckKeys();
        }

        if ((SAINPlugin.OpenEditorConfigEntry.Value.IsDown() && !DisplayingWindow) || SAINPlugin.OpenEditorButton.Value)
        {
            if (SAINPlugin.OpenEditorButton.Value)
            {
                SAINPlugin.OpenEditorButton.BoxedValue = false;
                SAINPlugin.OpenEditorButton.Value = false;
            }
            ToggleGUI();
        }
    }

    public static void LateUpdate()
    {
        if (DisplayingWindow)
        {
            CursorSettings.SetUnlockCursor(0, true);
        }
    }

    public static void OnGUI()
    {
        if (DisplayingWindow)
        {
            if (!CacheCreated)
            {
                CacheCreated = true;
                ColorsClass.CreateCache();
                TexturesClass.CreateCache();
                StylesClass.CreateCache();
            }

            CursorSettings.SetUnlockCursor(0, true);
#if SPT5_IL2CPP
            _mainWindowFunction ??= (GUI.WindowFunction)(System.Action<int>)MainWindowFunc;
            var previousMatrix = GUI.matrix;
            var scale = ScaledPivot;
            try
            {
                GUI.matrix = previousMatrix * Matrix4x4.Scale(new Vector3(scale.x, scale.y, 1));
                MainWindow = GUI.Window(0, MainWindow, _mainWindowFunction, new GUIContent("SAIN AI Settings Editor"), GetStyle(Style.window));
                MainWindow.x = Mathf.Clamp(MainWindow.x + dragDelta.x, 64 - MainWindow.width, Screen.width / scale.x - 64);
                MainWindow.y = Mathf.Clamp(MainWindow.y + dragDelta.y, 0, Screen.height / scale.y - 30);
                dragDelta = Vector2.zero;
            }
            finally { GUI.matrix = previousMatrix; }
#else
            GUIUtility.ScaleAroundPivot(ScaledPivot, Vector2.zero);
            MainWindow = GUI.Window(0, MainWindow, MainWindowFunc, "SAIN AI Settings Editor", GetStyle(Style.window));
#endif
#if SPT5_IL2CPP
            if (Event.current.isKey || Event.current.isMouse) Event.current.Use();
#else
            UnityInput.Current.ResetInputAxes();
#endif
            ConfigEditingTracker.Update();
        }
    }

    private static bool CacheCreated;

#if SPT5_IL2CPP
    private static GUI.WindowFunction _mainWindowFunction;
    private static bool draggingTitle;
    private static Vector2 dragDelta;
#endif

    private static void MainWindowFunc(int TWCWindowID)
    {
        HoveredTooltip = null;
#if !SPT5_IL2CPP
        GUI.FocusWindow(TWCWindowID);
#endif
        CheckKeys();
        if (ToggleKeyPressed || EscapeKeyPressed)
        {
            ToggleGUI();
            return;
        }
        CreateDragBar();
        CreateTopBarOptions();
        EEditorTab selectedTab = EditTabsClass.TabSelectMenu(35f, 3f, 0.5f);
        float space = DragRect.height + EditTabsClass.TabMenuRect.height;
        Space(space);
        GUITabs.CreateTabs(selectedTab);
        DrawTooltip();
    }

    private static void CreateDragBar()
    {
        GUI.DrawTexture(DragRect, DragBackgroundTexture, ScaleMode.StretchToFill, true, 0);
        GUI.Box(
            DragRect,
            $"SAIN {SAINVersionInfo.SAINVersion} GUI Editor | Preset: {SAINPlugin.LoadedPreset.Info.Name}",
            GetStyle(Style.dragBar)
        );
#if SPT5_IL2CPP
        var evt = Event.current;
        if (evt.button == 0 && evt.type == EventType.MouseDown && DragRect.Contains(evt.mousePosition))
        {
            draggingTitle = true;
            evt.Use();
        }
        if (draggingTitle && evt.type == EventType.MouseDrag)
        {
            dragDelta += evt.delta;
            evt.Use();
        }
        if (evt.rawType == EventType.MouseUp || !Input.GetMouseButton(0)) draggingTitle = false;
#else
        GUI.DragWindow(DragRect);
#endif
    }

    public static string ExceptionString = string.Empty;

    private static readonly GUIContent SaveContent = new(
        "Save All Changes",
        $"Save all changes to the SAIN server mod for preset '{SAINPlugin.LoadedPreset.Info.Name}'"
    );

    private static void CreateTopBarOptions()
    {
        SaveContent.tooltip = ConfigEditingTracker.GetUnsavedValuesString();

        var style = GetStyle(Style.botTypeGrid);
        var oldAlignment = style.alignment;
        style.alignment = TextAnchor.MiddleCenter;

        bool advancedEnabled = PresetHandler.EditorDefaults.AdvancedBotConfigs;
        string status = advancedEnabled ? "ON" : "OFF";
        bool newValue = GUI.Toggle(AdvRect, advancedEnabled, $"Advanced Settings: [{status}]", GetStyle(Style.botTypeGrid));
        if (advancedEnabled != newValue)
        {
            PlaySound(EUISoundType.MenuEscape);
            PresetHandler.EditorDefaults.AdvancedBotConfigs = newValue;
            PresetHandler.ExportEditorDefaults();
        }

        GUI.enabled = PresetHandler.CanEditCurrentPreset;
        TrackTooltip(SaveContent.tooltip, SaveAllRect);
        if (GUI.Button(SaveAllRect, SaveContent, GetStyle(Style.botTypeGrid)))
        {
            PlaySound(EUISoundType.InsuranceInsured);
            SAINPresetClass.ExportAll(SAINPlugin.LoadedPreset);
        }
        GUI.enabled = true;

        if (GUI.Button(ExitRect, "X", GetStyle(Style.botTypeGrid)))
        {
            PlaySound(EUISoundType.MenuEscape);
            ToggleGUI();
        }
        style.alignment = oldAlignment;
    }

    private static void DrawTooltip()
    {
        if (string.IsNullOrEmpty(HoveredTooltip)) return;

        const int width = 250;
        var x = Event.current.mousePosition.x;
        var y = Event.current.mousePosition.y + 15;
        if (x > Screen.width / 3)
        {
            x -= width;
        }

        var ToolTipStyle = GetStyle(Style.tooltip);
        var height = ToolTipStyle.CalcHeight(new GUIContent(HoveredTooltip), width) + 10;
        GUI.Box(new Rect(x, y, width, height), HoveredTooltip, ToolTipStyle);
    }

    public static bool DisplayingWindow
    {
        get { return CursorSettings.DisplayingWindow; }
        set { CursorSettings.DisplayingWindow = value; }
    }

    public static Rect OpenTabRect = new(0, 0, MainWindow.width, 1000f);

    private static Texture2D DragBackgroundTexture
    {
        get { return TexturesClass.GetTexture(EGraynessLevel.Mid); }
    }
}
