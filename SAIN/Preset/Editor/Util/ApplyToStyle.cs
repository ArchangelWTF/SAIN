using SAIN.Preset.Shared.Enums;
using UnityEngine;

namespace SAIN.Editor.Util;

internal class ApplyToStyle
{
    public static void BackgroundAllStates(Texture2D normal, params GUIStyle[] styles)
    {
        BackgroundOn(normal, styles);
        BackgroundNotOn(normal, styles);
    }

    public static void BackgroundAllStates(Texture2D normal, Texture2D active, params GUIStyle[] styles)
    {
        BackgroundOn(normal, styles);
        BackgroundNotOn(active, styles);
    }

    public static void BackgroundNotOn(Texture2D texture, params GUIStyle[] styles)
    {
        for (int i = 0; i < styles.Length; i++)
        {
            Background(texture, styles[i], StyleState.normal, StyleState.hover, StyleState.focused, StyleState.active);
        }
    }

    public static void BackgroundOn(Texture2D texture, params GUIStyle[] styles)
    {
        for (int i = 0; i < styles.Length; i++)
        {
            Background(texture, styles[i], StyleState.onNormal, StyleState.onHover, StyleState.onFocused, StyleState.onActive);
        }
    }

    public static void BackgroundNormal(Texture2D normal, Texture2D onNormal, params GUIStyle[] styles)
    {
        for (int i = 0; i < styles.Length; i++)
        {
            Background(normal, styles[i], StyleState.normal);
            Background(onNormal, styles[i], StyleState.onNormal);
        }
    }

    public static void BackgroundActive(Texture2D active, Texture2D onActive, params GUIStyle[] styles)
    {
        for (int i = 0; i < styles.Length; i++)
        {
            Background(active, styles[i], StyleState.active);
            Background(onActive, styles[i], StyleState.onActive);
        }
    }

    public static void BackgroundFocused(Texture2D focused, Texture2D onFocused, params GUIStyle[] styles)
    {
        for (int i = 0; i < styles.Length; i++)
        {
            Background(focused, styles[i], StyleState.focused);
            Background(onFocused, styles[i], StyleState.onFocused);
        }
    }

    public static void BackgroundHover(Texture2D hover, Texture2D onHover, params GUIStyle[] styles)
    {
        for (int i = 0; i < styles.Length; i++)
        {
            Background(hover, styles[i], StyleState.hover);
            Background(onHover, styles[i], StyleState.onHover);
        }
    }

    public static void BackgroundNormal(Texture2D normal, params GUIStyle[] styles)
    {
        BackgroundNormal(normal, normal, styles);
    }

    public static void BackgroundActive(Texture2D active, params GUIStyle[] styles)
    {
        BackgroundActive(active, active, styles);
    }

    public static void BackgroundFocused(Texture2D focused, params GUIStyle[] styles)
    {
        BackgroundFocused(focused, focused, styles);
    }

    public static void BackgroundHover(Texture2D hover, params GUIStyle[] styles)
    {
        BackgroundHover(hover, hover, styles);
    }

    public static void Background(Texture2D texture, GUIStyle style, params StyleState[] states)
    {
        if (System.Array.IndexOf(states, StyleState.normal) >= 0)
        {
            style.normal.background = texture;
        }

        if (System.Array.IndexOf(states, StyleState.onNormal) >= 0)
        {
            style.onNormal.background = texture;
        }

        if (System.Array.IndexOf(states, StyleState.active) >= 0)
        {
            style.active.background = texture;
        }

        if (System.Array.IndexOf(states, StyleState.onActive) >= 0)
        {
            style.onActive.background = texture;
        }

        if (System.Array.IndexOf(states, StyleState.hover) >= 0)
        {
            style.hover.background = texture;
        }

        if (System.Array.IndexOf(states, StyleState.onHover) >= 0)
        {
            style.onHover.background = texture;
        }

        if (System.Array.IndexOf(states, StyleState.focused) >= 0)
        {
            style.focused.background = texture;
        }

        if (System.Array.IndexOf(states, StyleState.onFocused) >= 0)
        {
            style.onFocused.background = texture;
        }
    }

    public static void TextColorAllStates(Color normal, params GUIStyle[] styles)
    {
        TextColorNotOn(normal, styles);
        TextColorOn(normal, styles);
    }

    public static void TextColorAllStates(Color normal, Color active, params GUIStyle[] styles)
    {
        TextColorNotOn(normal, styles);
        TextColorOn(active, styles);
    }

    public static void TextColorNotOn(Color texture, params GUIStyle[] styles)
    {
        for (int i = 0; i < styles.Length; i++)
        {
            TextColor(texture, styles[i], StyleState.normal, StyleState.hover, StyleState.focused, StyleState.active);
        }
    }

    public static void TextColorOn(Color texture, params GUIStyle[] styles)
    {
        for (int i = 0; i < styles.Length; i++)
        {
            TextColor(texture, styles[i], StyleState.onNormal, StyleState.onHover, StyleState.onFocused, StyleState.onActive);
        }
    }

    public static void TextColorNormal(Color normal, Color onNormal, params GUIStyle[] styles)
    {
        for (int i = 0; i < styles.Length; i++)
        {
            TextColor(normal, styles[i], StyleState.normal);
            TextColor(onNormal, styles[i], StyleState.onNormal);
        }
    }

    public static void TextColorActive(Color active, Color onActive, params GUIStyle[] styles)
    {
        for (int i = 0; i < styles.Length; i++)
        {
            TextColor(active, styles[i], StyleState.active);
            TextColor(onActive, styles[i], StyleState.onActive);
        }
    }

    public static void TextColorFocused(Color focused, Color onFocused, params GUIStyle[] styles)
    {
        for (int i = 0; i < styles.Length; i++)
        {
            TextColor(focused, styles[i], StyleState.focused);
            TextColor(onFocused, styles[i], StyleState.onFocused);
        }
    }

    public static void TextColorHover(Color hover, Color onHover, params GUIStyle[] styles)
    {
        for (int i = 0; i < styles.Length; i++)
        {
            TextColor(hover, styles[i], StyleState.hover);
            TextColor(onHover, styles[i], StyleState.onHover);
        }
    }

    public static void TextColorNormal(Color normal, params GUIStyle[] styles)
    {
        TextColorNormal(normal, normal, styles);
    }

    public static void TextColorActive(Color active, params GUIStyle[] styles)
    {
        TextColorActive(active, active, styles);
    }

    public static void TextColorFocused(Color focused, params GUIStyle[] styles)
    {
        TextColorFocused(focused, focused, styles);
    }

    public static void TextColorHover(Color hover, params GUIStyle[] styles)
    {
        TextColorHover(hover, hover, styles);
    }

    public static void TextColor(Color color, GUIStyle style, params StyleState[] states)
    {
        if (System.Array.IndexOf(states, StyleState.normal) >= 0)
        {
            style.normal.textColor = color;
        }

        if (System.Array.IndexOf(states, StyleState.onNormal) >= 0)
        {
            style.onNormal.textColor = color;
        }

        if (System.Array.IndexOf(states, StyleState.active) >= 0)
        {
            style.active.textColor = color;
        }

        if (System.Array.IndexOf(states, StyleState.onActive) >= 0)
        {
            style.onActive.textColor = color;
        }

        if (System.Array.IndexOf(states, StyleState.hover) >= 0)
        {
            style.hover.textColor = color;
        }

        if (System.Array.IndexOf(states, StyleState.onHover) >= 0)
        {
            style.onHover.textColor = color;
        }

        if (System.Array.IndexOf(states, StyleState.focused) >= 0)
        {
            style.focused.textColor = color;
        }

        if (System.Array.IndexOf(states, StyleState.onFocused) >= 0)
        {
            style.onFocused.textColor = color;
        }
    }
}
