using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;

namespace SAIN.Preset.Shared.GlobalSettings.Categories;

[DataContract]
public sealed class TacticalThreatSettings : SAINSettingsBase<TacticalThreatSettings>, ISAINSettings
{
    [DataMember, Name("Prioritize known threats")] public bool Enabled = true;
    [DataMember, Name("Target review interval (s)"), MinMax(.1f, 2)] public float Interval = .25f;
    [DataMember, Name("Keep a selected target (s)"), MinMax(0, 10)] public float Commitment = 2;
    [DataMember, Name("Remember a hit (s)"), MinMax(.25f, 10)] public float HitMemory = 3;
    [DataMember, Name("Remember incoming fire (s)"), MinMax(.25f, 10)] public float ShotMemory = 2;
    [DataMember, Name("Nearby visible threat (m)"), MinMax(1, 30)] public float CloseDistance = 15;
    [DataMember, Name("Immediate threat (m)"), MinMax(1, 30)] public float ImmediateDistance = 6;
    [DataMember, Name("Nearby footsteps (m)"), MinMax(1, 20)] public float FootstepDistance = 10;
    [DataMember, Name("Remember footsteps (s)"), MinMax(.1f, 5)] public float FootstepMemory = 1.5f;

    [OnDeserialized]
    private void OnDeserialized(StreamingContext _) => Update();

    public override void Update()
    {
        Interval = PerceptionBounds.Clamp(Interval, .1f, 2, .25f);
        Commitment = PerceptionBounds.Clamp(Commitment, 0, 10, 2);
        HitMemory = PerceptionBounds.Clamp(HitMemory, .25f, 10, 3);
        ShotMemory = PerceptionBounds.Clamp(ShotMemory, .25f, 10, 2);
        CloseDistance = PerceptionBounds.Clamp(CloseDistance, 1, 30, 15);
        ImmediateDistance = PerceptionBounds.Clamp(ImmediateDistance, 1, CloseDistance, System.Math.Min(6, CloseDistance));
        FootstepDistance = PerceptionBounds.Clamp(FootstepDistance, 1, 20, 10);
        FootstepMemory = PerceptionBounds.Clamp(FootstepMemory, .1f, 5, 1.5f);
    }
}
