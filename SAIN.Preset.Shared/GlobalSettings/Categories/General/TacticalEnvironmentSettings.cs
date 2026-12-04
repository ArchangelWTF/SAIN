using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;

namespace SAIN.Preset.Shared.GlobalSettings.Categories.General;

[DataContract]
public class TacticalEnvironmentSettings : SAINSettingsBase<TacticalEnvironmentSettings>, ISAINSettings
{
    [DataMember, Name("Observe tactical environment")]
    public bool Enabled = true;

    [DataMember, Name("Account for local light at first contact")]
    public bool LightBasedDetection = true;

    [DataMember, Name("Environment sample lifetime (seconds)"), MinMax(.1f, 2f, 100f)]
    public float Refresh = .5f;

    [DataMember, Name("Movement before resampling (meters)"), MinMax(.1f, 3f, 100f)]
    public float Movement = 1f;

    [DataMember, Name("Ceiling probe distance (meters)"), MinMax(2f, 30f, 1f)]
    public float CeilingDistance = 20f;
}
