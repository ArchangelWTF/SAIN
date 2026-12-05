namespace SAIN;

// Loading a preview in the editor constructs another GlobalSettingsClass. Only
// the selected preset can grant runtime permissions.
internal static class TacticalPresetPermissions
{
    internal static bool Jump => SAINPlugin.LoadedPreset?.GlobalSettings?.Move?.JUMP_TOGGLE == true;
    internal static bool Lean => SAINPlugin.LoadedPreset?.GlobalSettings?.Move?.LEAN_TOGGLE == true;
    internal static bool Suppress => SAINPlugin.LoadedPreset?.GlobalSettings?.Mind?.TARGET_SUPPRESS_TOGGLE == true;
}
