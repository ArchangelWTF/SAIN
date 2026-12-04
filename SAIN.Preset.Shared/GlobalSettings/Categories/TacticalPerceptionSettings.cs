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

    [DataMember, Name("Minimum height difference (m)"), MinMax(2f, 5f)]
    public float MinimumHeight = 2.5f;

    [DataMember, Name("Other sounds · one floor"), MinMax(.1f, 1f)]
    public float OneFloorOther = .5f;

    [DataMember, Name("Other sounds · several floors"), MinMax(.1f, 1f)]
    public float SeveralFloorsOther = .3f;

    [DataMember, Name("Gunshots · one floor"), MinMax(.1f, 1f)]
    public float OneFloorGunfire = 1f;

    [DataMember, Name("Gunshots · several floors"), MinMax(.1f, 1f)]
    public float SeveralFloorsGunfire = .85f;

    [OnDeserialized]
    private void OnDeserialized(StreamingContext context) => Update();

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

    [DataMember, Name("Attention adjustment starts within (m)"), MinMax(1f, 12f)]
    public float StartDistance = 6f;

    [DataMember, Name("Cap base sight delay within (m)"), MinMax(.5f, 11.9f)]
    public float FullDistance = 3f;

    [DataMember, Name("Attention adjustment (%)"), MinMax(0f, 100f)]
    public float ReductionPercent = 100f;

    [OnDeserialized]
    private void OnDeserialized(StreamingContext context) => Update();

    public override void Update()
    {
        StartDistance = PerceptionBounds.Clamp(StartDistance, 1f, 12f, 6f);
        FullDistance = PerceptionBounds.Clamp(FullDistance, .5f, StartDistance - .1f, 3f);
        ReductionPercent = PerceptionBounds.Clamp(ReductionPercent, 0f, 100f, 100f);
    }
}

internal static class PerceptionBounds
{
    internal static float Clamp(float value, float min, float max, float fallback) =>
        Math.Clamp(float.IsNaN(value) || float.IsInfinity(value) ? fallback : value, min, max);
}
