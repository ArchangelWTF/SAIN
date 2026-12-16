using System;
using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;

namespace SAIN.Preset.Shared.GlobalSettings.Categories;

[DataContract]
public sealed class FloorHearingSettings : SAINSettingsBase<FloorHearingSettings>, ISAINSettings
{
    [DataMember, Name("Reduce sound across floors")]
    [Description("Reduce hearing range indoors when the source is on another level and out of sight.")]
    public bool Enabled = true;

    [Description("Smallest vertical separation in metres before a sound can be treated as coming from another floor.")]
    [DataMember, Name("Minimum height difference (m)"), MinMax(2f, 5f)]
    public float MinimumHeight = 2.5f;

    [Description("Scales how far ordinary sounds carry across one floor. At 0.5 they reach half as far.")]
    [DataMember, Name("Other sounds · one floor"), MinMax(.1f, 1f)]
    public float OneFloorOther = .5f;

    [Description("Scales how far ordinary sounds carry across multiple floors. Lower values shorten their reach.")]
    [DataMember, Name("Other sounds · several floors"), MinMax(.1f, 1f)]
    public float SeveralFloorsOther = .3f;

    [Description("Scales how far gunshots carry across one floor. At 1 their range is unchanged.")]
    [DataMember, Name("Gunshots · one floor"), MinMax(.1f, 1f)]
    public float OneFloorGunfire = 1f;

    [Description("Scales how far gunshots carry across multiple floors. Lower values make distant shots harder to hear.")]
    [DataMember, Name("Gunshots · several floors"), MinMax(.1f, 1f)]
    public float SeveralFloorsGunfire = .85f;

    [OnDeserialized]
    private void OnDeserialized(StreamingContext context)
    {
        Update();
    }

    public override void Update()
    {
        MinimumHeight = PerceptionBounds.Clamp(MinimumHeight, 2f, 5f, 2.5f);
        OneFloorOther = PerceptionBounds.Clamp(OneFloorOther, .1f, 1f, .5f);
        SeveralFloorsOther = PerceptionBounds.Clamp(SeveralFloorsOther, .1f, OneFloorOther, .3f);
        OneFloorGunfire = PerceptionBounds.Clamp(OneFloorGunfire, .1f, 1f, 1f);
        SeveralFloorsGunfire = PerceptionBounds.Clamp(SeveralFloorsGunfire, .1f, OneFloorGunfire, .85f);
    }
}

[DataContract]
public sealed class CloseDetectionSettings : SAINSettingsBase<CloseDetectionSettings>, ISAINSettings
{
    [DataMember, Name("Adjust close-range visual detection")]
    [Description("Reduce distraction during native sight acquisition when an opponent is close.")]
    public bool Enabled = true;

    [Description("Inside this distance in metres, a bot can spot an opponent faster despite distractions.")]
    [DataMember, Name("Attention adjustment starts within (m)"), MinMax(1f, 12f)]
    public float StartDistance = 6f;

    [Description("Inside this closer distance, in metres, the adjustment also caps the base delay for spotting the opponent.")]
    [DataMember, Name("Cap base sight delay within (m)"), MinMax(.5f, 11.9f)]
    public float FullDistance = 3f;

    [Description("How much of the close-range adjustment to apply. Use 0% for normal sight timing or 100% for the full effect.")]
    [DataMember, Name("Attention adjustment (%)"), MinMax(0f, 100f)]
    public float ReductionPercent = 100f;

    [OnDeserialized]
    private void OnDeserialized(StreamingContext context)
    {
        Update();
    }

    public override void Update()
    {
        StartDistance = PerceptionBounds.Clamp(StartDistance, 1f, 12f, 6f);
        FullDistance = PerceptionBounds.Clamp(FullDistance, .5f, StartDistance - .1f, 3f);
        ReductionPercent = PerceptionBounds.Clamp(ReductionPercent, 0f, 100f, 100f);
    }
}

internal static class PerceptionBounds
{
    internal static float Clamp(float value, float min, float max, float fallback)
    {
        return Math.Clamp(float.IsNaN(value) || float.IsInfinity(value) ? fallback : value, min, max);
    }
}
