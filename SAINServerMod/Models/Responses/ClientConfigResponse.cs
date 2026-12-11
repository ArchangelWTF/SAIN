namespace SAINServerMod.Models.Responses;

public sealed class ClientConfigResponse
{
    public string? ForcedPresetName { get; set; }
    public bool HumanOpponentsOnly { get; set; }
    public bool EditingAllowed { get; set; }
    public SAIN.Preset.Shared.Tactics.TacticalProfile? Tactics { get; set; }
}
