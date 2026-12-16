using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;
using SAIN.Preset.Shared.GlobalSettings;

namespace SAIN.Preset.Shared.BotSettings.SAINSettings.Categories;

[DataContract]
public class SAINCoreSettings : SAINSettingsBase<SAINCoreSettings>, ISAINSettings
{
    [DataMember]
    [Category("Vision")]
    [Name("Field of View")]
    [MinMax(45f, 180f)]
    public float VisibleAngle = 160f;

    [DataMember]
    [Category("Vision")]
    [Name("Base vision distance (m)")]
    [Description("How far this bot can see before difficulty, light and weather affect visibility.")]
    [MinMax(50f, 500f)]
    public float VisibleDistance = 150f;

    [DataMember]
    [Category("Vision")]
    [Name("Base spotting speed")]
    [Description(
        "Higher values let this bot notice an exposed enemy sooner. At 1, only the usual difficulty and visibility modifiers apply."
    )]
    [MinMax(0.001f, 10f, 10000f)]
    [Advanced]
    public float GainSightCoef = 1f;

    [DataMember]
    [Category("Aim and Shoot")]
    [Name("Base aim time multiplier")]
    [Description("Higher values make this bot take longer to aim. The maximum aim time still applies.")]
    [MinMax(0.01f, 10f, 100f)]
    [Advanced]
    [CopyValue]
    public float AccuratySpeed = 0.3f;

    [DataMember]
    [Category("Aim and Shoot")]
    [Name("Base spread per metre")]
    [Description("Higher values make shots spread out more with distance. Close-range loadouts have a separate setting.")]
    [MinMax(0.001f, 1f, 1000f)]
    [Advanced]
    [CopyValue]
    public float ScatteringPerMeter = 0.08f;

    [DataMember]
    [Category("Aim and Shoot")]
    [Name("Close-range spread per metre")]
    [Description("Used when the game classifies the current weapon as close-range. Higher values increase spread at the same distance.")]
    [MinMax(0.001f, 1f, 1000f)]
    [Advanced]
    [CopyValue]
    public float ScatteringClosePerMeter = 0.12f;

    [DataMember]
    [Category("Hearing")]
    [Name("Hearing Distance Multiplier")]
    [Description("Modifies the distance that this bot can hear sounds")]
    [MinMax(0.1f, 3f, 1000f)]
    public float HearingDistanceMulti = 1f;

    [DataMember]
    [Name("Can Use Grenades")]
    public bool CanGrenade = true;

    [Hidden]
    [IgnoreDataMember]
    public bool CanRun = true;

    [Hidden]
    [IgnoreDataMember]
    public float DamageCoeff = 1f;
}
