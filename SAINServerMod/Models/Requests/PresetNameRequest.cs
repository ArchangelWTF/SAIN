using SPTarkov.Server.Core.Models.Utils;

namespace SAINServerMod.Models.Requests;

public sealed record PresetNameRequest : IRequestData
{
    [System.Text.Json.Serialization.JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;
}
