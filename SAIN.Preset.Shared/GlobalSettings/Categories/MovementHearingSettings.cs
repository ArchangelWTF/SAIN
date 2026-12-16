using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;

namespace SAIN.Preset.Shared.GlobalSettings.Categories;

[DataContract]
public sealed class MovementHearingSettings : SAINSettingsBase<MovementHearingSettings>, ISAINSettings
{
    [Description("Lets bots hear movement sounds made by other AI characters.")]
    [DataMember, Name("Hear AI movement")]
    public bool Enabled = true;

    [Description("Lets an AI character's walking and sprinting footsteps produce sounds other bots can hear.")]
    [DataMember, Name("Footsteps and sprints")]
    public bool Footsteps = true;

    [Description("Lets a bot hear nearby AI characters jumping and landing.")]
    [DataMember, Name("Jumps and landings")]
    public bool JumpsAndLandings = true;

    [Description("Uses different hearing distances for quiet steps, walking and sprinting.")]
    [DataMember, Name("Use distance by gait")]
    public bool GaitBasedRange = true;

    [Description("Base distance in metres at which a bot can hear quiet AI footsteps.")]
    [DataMember, Name("Quiet step (m)"), MinMax(.1f, 100f)]
    public float QuietRangeMeters = 5f;

    [Description("Base distance in metres at which normal AI walking footsteps can be heard.")]
    [DataMember, Name("Walking (m)"), MinMax(.1f, 100f)]
    public float WalkRangeMeters = 20f;

    [Description("Base distance in metres at which a running AI character's footsteps can be heard.")]
    [DataMember, Name("Sprinting (m)"), MinMax(.1f, 100f)]
    public float SprintRangeMeters = 30f;

    [Description("Scales how far jumps and landings can be heard. It also scales footsteps when separate ranges by gait are off.")]
    [DataMember, Name("Native range multiplier"), MinMax(.25f, 2f)]
    public float RangeMultiplier = 1f;

    [Description("Minimum seconds between repeated movement sound reports.")]
    [DataMember, Name("Repeat interval (s)"), MinMax(.05f, 1f)]
    public float MinimumInterval = .2f;

    [OnDeserialized]
    private void OnDeserialized(StreamingContext context)
    {
        Update();
    }

    public override void Update()
    {
        QuietRangeMeters = PerceptionBounds.Clamp(QuietRangeMeters, .1f, 99.8f, 5f);
        WalkRangeMeters = PerceptionBounds.Clamp(WalkRangeMeters, QuietRangeMeters + .05f, 99.9f, 20f);
        SprintRangeMeters = PerceptionBounds.Clamp(SprintRangeMeters, WalkRangeMeters + .05f, 100f, 30f);
        RangeMultiplier = PerceptionBounds.Clamp(RangeMultiplier, .25f, 2f, 1f);
        MinimumInterval = PerceptionBounds.Clamp(MinimumInterval, .05f, 1f, .2f);
    }
}
