using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;

namespace SAIN.Preset.Shared.GlobalSettings.Categories;

[DataContract]
public sealed class TacticalTravelAimSettings : SAINSettingsBase<TacticalTravelAimSettings>, ISAINSettings
{
    [DataMember, Name("Lower sights during tactical movement")] public bool Enabled = true;
    [DataMember, Name("Moving to cover")] public bool Cover = true;
    [DataMember, Name("Retreating")] public bool Retreat = true;
    [DataMember, Name("Avoiding a grenade")] public bool Flee = true;
    [DataMember, Name("Pushing a contact")] public bool Push = true;
    [DataMember, Name("Time after shooting (s)"), MinMax(.1f, 1f)] public float SinceShot = .3f;
    [DataMember, Name("Time before lowering again (s)"), MinMax(.2f, 1f)] public float Stability = .4f;
    [DataMember, Name("Movement check interval (s)"), MinMax(.05f, .2f)] public float Refresh = .1f;

    [OnDeserialized]
    private void OnDeserialized(StreamingContext _) => Update();
    public override void Update()
    {
        SinceShot = PerceptionBounds.Clamp(SinceShot, .1f, 1, .3f);
        Stability = PerceptionBounds.Clamp(Stability, .2f, 1, .4f);
        Refresh = PerceptionBounds.Clamp(Refresh, .05f, .2f, .1f);
    }
}
