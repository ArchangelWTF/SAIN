using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;

namespace SAIN.Preset.Shared.GlobalSettings.Categories.General;

[DataContract]
public class TacticalEnvironmentSettings : SAINSettingsBase<TacticalEnvironmentSettings>, ISAINSettings
{
    [DataMember, Name("Observe tactical environment")]
    public bool Enabled = true;

    [DataMember, Name("Combat steps")]
    public bool CombatSteps = true;

    [DataMember, Name("Pause to fire")]
    public bool FirePauses = true;

    [DataMember, Name("Peek from cover")]
    public bool CornerPeeks = true;

    [DataMember, Name("Combat head movement")]
    public bool CombatLeans = true;

    [DataMember, Name("Pursue around a corner")]
    public bool CornerChases = true;

    [DataMember, Name("Prefire during a corner chase")]
    public bool CornerPrefire = true;

    [DataMember, Name("Watch known approaches")]
    public bool WatchApproach = true;

    [DataMember, Name("Step or stand to see an approach")]
    public bool OpenAngles = true;

    [DataMember, Name("Weave during retreats")]
    public bool RetreatWeave = true;

    [DataMember, Name("Tactical jumps")]
    public bool TacticalJumps = true;

    [DataMember, Name("Relocate outdoors")]
    public bool Relocation = true;

    [DataMember, Name("Feint at cover")]
    public bool CoverFeints = true;

    [DataMember, Name("Avoid unfavorable fights")]
    public bool AvoidConflicts = true;

    [DataMember, Name("Use local tactical outcomes")]
    public bool LearnOutcomes = true;

    [DataMember, Name("Account for local light at first contact")]
    public bool LightBasedDetection = true;

    [DataMember, Name("Environment sample lifetime (seconds)"), MinMax(.1f, 2f, 100f)]
    public float Refresh = .5f;

    [DataMember, Name("Movement before resampling (meters)"), MinMax(.1f, 3f, 100f)]
    public float Movement = 1f;

    [DataMember, Name("Ceiling probe distance (meters)"), MinMax(2f, 30f, 1f)]
    public float CeilingDistance = 20f;
}
