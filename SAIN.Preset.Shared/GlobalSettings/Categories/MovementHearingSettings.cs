using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;

namespace SAIN.Preset.Shared.GlobalSettings.Categories;

[DataContract]
public sealed class MovementHearingSettings : SAINSettingsBase<MovementHearingSettings>, ISAINSettings
{
    [DataMember, Name("Hear AI movement")] public bool Enabled = true;
    [DataMember, Name("Footsteps and sprints")] public bool Footsteps = true;
    [DataMember, Name("Jumps and landings")] public bool JumpsAndLandings = true;
    [DataMember, Name("Use distance by gait")] public bool GaitBasedRange = true;
    [DataMember, Name("Quiet step (m)"), MinMax(.1f, 100f)] public float QuietRangeMeters = 5f;
    [DataMember, Name("Walking (m)"), MinMax(.1f, 100f)] public float WalkRangeMeters = 20f;
    [DataMember, Name("Sprinting (m)"), MinMax(.1f, 100f)] public float SprintRangeMeters = 30f;
    [DataMember, Name("Native range multiplier"), MinMax(.25f, 2f)] public float RangeMultiplier = 1f;
    [DataMember, Name("Repeat interval (s)"), MinMax(.05f, 1f)] public float MinimumInterval = .2f;

    [OnDeserialized]
    private void OnDeserialized(StreamingContext context) => Update();

    public override void Update()
    {
        QuietRangeMeters = PerceptionBounds.Clamp(QuietRangeMeters, .1f, 99.8f, 5f);
        WalkRangeMeters = PerceptionBounds.Clamp(WalkRangeMeters, QuietRangeMeters + .05f, 99.9f, 20f);
        SprintRangeMeters = PerceptionBounds.Clamp(SprintRangeMeters, WalkRangeMeters + .05f, 100f, 30f);
        RangeMultiplier = PerceptionBounds.Clamp(RangeMultiplier, .25f, 2f, 1f);
        MinimumInterval = PerceptionBounds.Clamp(MinimumInterval, .05f, 1f, .2f);
    }
}
