using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;

namespace SAIN.Preset.Shared.GlobalSettings.Categories;

[DataContract]
public sealed class TacticalOpponentSettings : SAINSettingsBase<TacticalOpponentSettings>, ISAINSettings
{
    [DataMember, Name("Remember personally observed opponent equipment")] public bool Enabled = true;
    [DataMember, Name("Required observation (s)"), MinMax(.25f,3f)] public float Observation = .5f;
    [DataMember, Name("Weapon observation range (m)"), MinMax(5f,100f)] public float WeaponRange = 50;
    [DataMember, Name("Protection observation range (m)"), MinMax(5f,100f)] public float ProtectionRange = 25;
    [DataMember, Name("Weapon memory (s)"), MinMax(1f,20f)] public float WeaponMemory = 5;
    [DataMember, Name("Protection memory (s)"), MinMax(1f,30f)] public float ProtectionMemory = 15;
    [DataMember, Name("Injury cue memory (s)"), MinMax(.5f,10f)] public float InjuryMemory = 3;

    [OnDeserialized]
    private void OnDeserialized(StreamingContext _) => Update();

    public override void Update()
    {
        Observation = PerceptionBounds.Clamp(Observation,.25f,3,.5f);
        WeaponRange = PerceptionBounds.Clamp(WeaponRange,5,100,50);
        ProtectionRange = PerceptionBounds.Clamp(ProtectionRange,5,WeaponRange,25);
        WeaponMemory = PerceptionBounds.Clamp(WeaponMemory,1,20,5);
        ProtectionMemory = PerceptionBounds.Clamp(ProtectionMemory,1,30,15);
        InjuryMemory = PerceptionBounds.Clamp(InjuryMemory,.5f,10,3);
    }
}
