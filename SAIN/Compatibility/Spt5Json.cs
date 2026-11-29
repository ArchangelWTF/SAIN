#if SPT5_IL2CPP
using System.Reflection;
using System.Runtime.Serialization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace SAIN.Compatibility;

internal static class Spt5Json
{
    private static readonly JsonSerializerOptions PresetSettings = new()
    {
        IncludeFields = true,
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { KeepDataContractMembers } },
    };

    private static readonly JsonSerializerOptions RequestSettings = new(PresetSettings)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
    };

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, RequestSettings);

    public static T Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json, PresetSettings);

    public static string SerializePreset<T>(T value) => JsonSerializer.Serialize(value, PresetSettings);

    private static void KeepDataContractMembers(JsonTypeInfo typeInfo)
    {
        if (typeInfo.Kind != JsonTypeInfoKind.Object || typeInfo.Type.GetCustomAttribute<DataContractAttribute>() == null)
        {
            return;
        }

        for (int index = typeInfo.Properties.Count - 1; index >= 0; index--)
        {
            var property = typeInfo.Properties[index];
            if (property.AttributeProvider is not MemberInfo member || member.GetCustomAttribute<DataMemberAttribute>() == null)
            {
                typeInfo.Properties.RemoveAt(index);
            }
        }
    }
}
#endif
