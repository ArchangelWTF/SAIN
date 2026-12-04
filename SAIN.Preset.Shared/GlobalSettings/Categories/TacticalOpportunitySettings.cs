using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;
using SAIN.Preset.Shared.Enums;

namespace SAIN.Preset.Shared.GlobalSettings.Categories;

[DataContract]
public sealed class TacticalOpportunitySettings : SAINSettingsBase<TacticalOpportunitySettings>, ISAINSettings
{
    [DataMember, Name("Act on personally heard opportunities")] public bool Enabled = true;
    [DataMember, Name("Reload window (s)"), MinMax(1f,25f)] public float Reload = 2.5f;
    [DataMember, Name("Healing window (s)"), MinMax(1f,25f)] public float Heal = 4;
    [DataMember, Name("Surgery window (s)"), MinMax(1f,25f)] public float Surgery = 12;
    [DataMember, Name("Looting window (s)"), MinMax(1f,25f)] public float Loot = 2;
    [DataMember, Name("Dry fire window (s)"), MinMax(1f,25f)] public float DryFire = 1.5f;
    [DataMember, Name("Maximum route length (m)"), MinMax(1f,50f)] public float MaxPath = 25;
    [DataMember, Name("Silence before a repeated cue starts a new episode (s)"), MinMax(25f,120f)] public float RearmSilence = 30;

    public float Window(SAINSoundType type) => type switch
    {
        SAINSoundType.Reload => Reload, SAINSoundType.Heal => Heal, SAINSoundType.Surgery => Surgery,
        SAINSoundType.Looting => Loot, SAINSoundType.DryFire => DryFire, _ => 0
    };

    [OnDeserialized]
    private void OnDeserialized(StreamingContext _) => Update();

    public override void Update()
    {
        Reload = PerceptionBounds.Clamp(Reload,1,25,2.5f);
        Heal = PerceptionBounds.Clamp(Heal,1,25,4);
        Surgery = PerceptionBounds.Clamp(Surgery,1,25,12);
        Loot = PerceptionBounds.Clamp(Loot,1,25,2);
        DryFire = PerceptionBounds.Clamp(DryFire,1,25,1.5f);
        MaxPath = PerceptionBounds.Clamp(MaxPath,1,50,25);
        RearmSilence = PerceptionBounds.Clamp(RearmSilence,25,120,30);
    }
}
