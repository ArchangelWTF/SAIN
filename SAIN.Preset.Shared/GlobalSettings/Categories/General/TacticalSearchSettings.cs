using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;

namespace SAIN.Preset.Shared.GlobalSettings.Categories.General;

[DataContract]
public class TacticalSearchSettings : SAINSettingsBase<TacticalSearchSettings>, ISAINSettings
{
    [DataMember] public bool QuietApproach = true;
    [DataMember, MinMax(5f, 60f, 1f)] public float WalkDistance = 30f;
    [DataMember, MinMax(1f, 60f, 1f)] public float CrouchDistance = 12f;
    [DataMember, MinMax(1f, 40f, 1f)] public float QuietBudget = 20f;
    [DataMember, MinMax(0f, 10f, 10f)] public float SinceSeen = 3f;
    [DataMember, MinMax(1f, 15f, 10f)] public float SinceFire = 5f;
    [DataMember, MinMax(.4f, 1f, 100f)] public float WalkSpeed = .7f;
    [DataMember, MinMax(.25f, 1f, 100f)] public float CrouchSpeed = .45f;
    [DataMember, MinMax(.4f, 1f, 100f)] public float CrouchPose = .6f;
    [DataMember, MinMax(5f, 100f, 1f)] public float AmbushRadius = 45f;
    [DataMember] public bool InvestigateSilentContact = true;
    [DataMember] public bool ForgetEmptySearch = true;
    [DataMember, MinMax(5f, 120f, 1f)] public float ForgetAfterSilence = 20f;
}
