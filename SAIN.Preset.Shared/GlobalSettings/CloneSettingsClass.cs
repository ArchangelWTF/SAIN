using System;
using System.Reflection;

namespace SAIN.Preset.Shared.GlobalSettings;

public static class CloneSettingsClass
{
    public static void CopyFields(object original, object clone)
    {
        Type type = original.GetType();
        // A preset copy owns instance settings; static defaults belong to the
        // type and must never be assigned (CoreCLR rejects static readonly writes).
        FieldInfo[] fields = type.GetFields(BindingFlags.Public | BindingFlags.Instance);

        foreach (FieldInfo field in fields)
        {
            var fieldType = field.FieldType;
            if (fieldType == type)
            {
                continue;
            }

            object originalValue = field.GetValue(original);
            field.SetValue(clone, originalValue);
        }
    }
}
