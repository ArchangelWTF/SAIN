using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;

namespace SAIN.Preset.Shared.GlobalSettings.Categories.General;

[DataContract]
public class TacticalSearchSettings : SAINSettingsBase<TacticalSearchSettings>, ISAINSettings
{
    [Description("Lets a searching bot slow down and then crouch as it approaches the last known enemy position.")]
    [DataMember]
    public bool QuietApproach = true;

    [Description("Remaining route length in metres at which the bot can start a quiet approach on foot.")]
    [DataMember, MinMax(5f, 60f, 1f)]
    public float WalkDistance = 30f;

    [Description("Remaining route length in metres at which a quietly approaching bot switches to a crouch.")]
    [DataMember, MinMax(1f, 60f, 1f)]
    public float CrouchDistance = 12f;

    [Description("Maximum seconds the bot spends on a quiet approach to the same contact.")]
    [DataMember, MinMax(1f, 40f, 1f)]
    public float QuietBudget = 20f;

    [Description("Seconds since the bot last saw the enemy before a quiet approach is possible.")]
    [DataMember, MinMax(0f, 10f, 10f)]
    public float SinceSeen = 3f;

    [Description("Seconds since the bot last came under fire before it can approach quietly.")]
    [DataMember, MinMax(1f, 15f, 10f)]
    public float SinceFire = 5f;

    [Description("Walking speed during a quiet approach. Lower values make the bot move more slowly.")]
    [DataMember, MinMax(.4f, 1f, 100f)]
    public float WalkSpeed = .7f;

    [Description("Movement speed once the bot crouches during its approach. Lower values make it slower.")]
    [DataMember, MinMax(.25f, 1f, 100f)]
    public float CrouchSpeed = .45f;

    [Description("How low the bot crouches near the search target. Lower values bring it closer to the ground.")]
    [DataMember, MinMax(.4f, 1f, 100f)]
    public float CrouchPose = .6f;

    [Description("Distance in metres around the last known enemy position where a bot can hold an ambush.")]
    [DataMember, MinMax(5f, 100f, 1f)]
    public float AmbushRadius = 45f;

    [Description("Lets a bot investigate a sound it personally heard when the source has since gone quiet.")]
    [DataMember]
    public bool InvestigateSilentContact = true;

    [Description("Lets the bot give up on an old contact after checking the last known location and finding nothing.")]
    [DataMember]
    public bool ForgetEmptySearch = true;

    [Description("Seconds without fresh information before a bot can forget a contact after an empty search.")]
    [DataMember, MinMax(5f, 120f, 1f)]
    public float ForgetAfterSilence = 20f;
}
