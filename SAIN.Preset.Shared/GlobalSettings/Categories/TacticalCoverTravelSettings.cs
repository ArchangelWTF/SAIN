using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;

namespace SAIN.Preset.Shared.GlobalSettings.Categories;

[DataContract]
public sealed class TacticalCoverTravelSettings : SAINSettingsBase<TacticalCoverTravelSettings>, ISAINSettings
{
    [DataMember, Name("Face a recent contact while moving to cover")] public bool Enabled = true;
    [DataMember, Name("Maximum contact distance (m)"), MinMax(5f, 60f)] public float CloseDistance = 30;
    [DataMember, Name("Personal sight memory (s)"), MinMax(.5f, 5f)] public float VisionAge = 4;
    [DataMember, Name("Keep native sprint within this distance (m)"), MinMax(2f, 12f)] public float ShortDash = 8;

    [OnDeserialized]
    private void OnDeserialized(StreamingContext _) => Update();
    public override void Update()
    {
        CloseDistance = PerceptionBounds.Clamp(CloseDistance,5,60,30);
        VisionAge = PerceptionBounds.Clamp(VisionAge,.5f,5,4);
        ShortDash = PerceptionBounds.Clamp(ShortDash,2,12,8);
    }

    public bool FaceContact(float sightAge, float squaredThreatDistance, float squaredCoverDistance) =>
        Enabled && sightAge >= 0 && sightAge < VisionAge && squaredThreatDistance >= 0 &&
        squaredThreatDistance <= CloseDistance * CloseDistance && float.IsFinite(squaredCoverDistance) &&
        squaredCoverDistance > ShortDash * ShortDash;
}
