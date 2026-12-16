using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;
using SAIN.Preset.Shared.GlobalSettings;

namespace SAIN.Preset.Shared.Personalities.BasePersonality.Categories;

[DataContract]
public class PersonalityCoverSettings : SAINSettingsBase<PersonalityCoverSettings>, ISAINSettings
{
    public PersonalityCoverSettings() { }

    public PersonalityCoverSettings(bool createDefaults) { }

    [DataMember]
    [Advanced]
    public bool CanShiftCoverPosition = true;

    [DataMember]
    [Advanced]
    [Name("Wait before changing cover")]
    [Description(
        "Scales the time spent waiting for a change of position. At 0.5 the bot considers moving twice as soon. At 2 it waits twice as long."
    )]
    [MinMax(0f, 5f, 100f)]
    public float ShiftCoverTimeMultiplier = 1f;

    [DataMember]
    [Percentage0to1]
    [Advanced]
    public float MoveToCoverNoEnemySpeed = 1f;

    [DataMember]
    [Percentage0to1]
    [Advanced]
    public float MoveToCoverNoEnemyPose = 1f;

    [DataMember]
    [Percentage0to1]
    [Advanced]
    public float MoveToCoverHasEnemySpeed = 1f;

    [DataMember]
    [Percentage0to1]
    [Advanced]
    public float MoveToCoverHasEnemyPose = 1f;
}
