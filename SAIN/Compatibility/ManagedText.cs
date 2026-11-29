#if SPT5_IL2CPP
using System.Text;
using UnityEngine;

namespace SAIN.Compatibility;

internal static class ManagedText
{
    internal static StringBuilder AppendLine(this StringBuilder builder, string value, Color color)
    {
        return AppendColor(builder, value, color).AppendLine();
    }

    internal static StringBuilder AppendLabeledValue(this StringBuilder builder, string label, string value,
        Color labelColor, Color valueColor, bool newLine = true)
    {
        AppendColor(builder, label, labelColor).Append(": ");
        AppendColor(builder, value, valueColor);
        return newLine ? builder.AppendLine() : builder;
    }

    private static StringBuilder AppendColor(StringBuilder builder, string value, Color color)
    {
        return builder.Append("<color=#").Append(ColorUtility.ToHtmlStringRGBA(color))
            .Append('>').Append(value).Append("</color>");
    }
}
#endif
