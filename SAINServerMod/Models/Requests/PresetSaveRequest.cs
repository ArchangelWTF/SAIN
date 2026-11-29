using SPTarkov.Server.Core.Models.Utils;

namespace SAINServerMod.Models.Requests;

public sealed record PresetSaveRequest : IRequestData
{
    [System.Text.Json.Serialization.JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;
    [System.Text.Json.Serialization.JsonPropertyName("presetJson")]
    public string PresetJson { get; set; } = string.Empty;
}
