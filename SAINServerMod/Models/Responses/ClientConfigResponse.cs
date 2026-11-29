namespace SAINServerMod.Models.Responses;

public sealed class ClientConfigResponse
{
    public string? ForcedPresetName { get; set; }
    public bool EditingAllowed { get; set; }
    public string? WebSocketUrl { get; set; }
}
