using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;

namespace SAIN.Preset.Shared.GlobalSettings.Categories;

[DataContract]
public sealed class TacticalOpponentSettings : SAINSettingsBase<TacticalOpponentSettings>, ISAINSettings
{
    [Description("Lets a bot remember equipment and injuries it has personally observed on an enemy.")]
    [DataMember, Name("Remember personally observed opponent equipment")]
    public bool Enabled = true;

    [Description("Seconds the bot needs to observe the enemy before identifying its equipment.")]
    [DataMember, Name("Required observation (s)"), MinMax(.25f, 3f)]
    public float Observation = .5f;

    [Description("Farthest distance in metres at which the bot can identify an enemy's weapon.")]
    [DataMember, Name("Weapon observation range (m)"), MinMax(5f, 100f)]
    public float WeaponRange = 50;

    [Description("Farthest distance in metres at which the bot can assess an enemy's protection.")]
    [DataMember, Name("Protection observation range (m)"), MinMax(5f, 100f)]
    public float ProtectionRange = 25;

    [Description("Seconds the bot remembers the weapon it saw the enemy carrying.")]
    [DataMember, Name("Weapon memory (s)"), MinMax(1f, 20f)]
    public float WeaponMemory = 5;

    [Description("Seconds an observation of the enemy's protection stays useful.")]
    [DataMember, Name("Protection memory (s)"), MinMax(1f, 30f)]
    public float ProtectionMemory = 15;

    [Description("Seconds the bot remembers a sign that the enemy was hurt.")]
    [DataMember, Name("Injury cue memory (s)"), MinMax(.5f, 10f)]
    public float InjuryMemory = 3;

    [OnDeserialized]
    private void OnDeserialized(StreamingContext _)
    {
        Update();
    }

    public override void Update()
    {
        Observation = PerceptionBounds.Clamp(Observation, .25f, 3, .5f);
        WeaponRange = PerceptionBounds.Clamp(WeaponRange, 5, 100, 50);
        ProtectionRange = PerceptionBounds.Clamp(ProtectionRange, 5, WeaponRange, 25);
        WeaponMemory = PerceptionBounds.Clamp(WeaponMemory, 1, 20, 5);
        ProtectionMemory = PerceptionBounds.Clamp(ProtectionMemory, 1, 30, 15);
        InjuryMemory = PerceptionBounds.Clamp(InjuryMemory, .5f, 10, 3);
    }
}
