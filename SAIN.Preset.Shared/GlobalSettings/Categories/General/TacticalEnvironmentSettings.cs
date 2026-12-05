using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;

namespace SAIN.Preset.Shared.GlobalSettings.Categories.General;

[DataContract]
public class TacticalEnvironmentSettings : SAINSettingsBase<TacticalEnvironmentSettings>, ISAINSettings
{
    [Description("Lets bots check their surroundings, including overhead cover, when choosing tactics suited to the area.")]
    [DataMember, Name("Observe tactical environment")]
    public bool Enabled = true;

    [Description("Lets a bot take short steps during a fight to change where it fires or peeks from.")]
    [DataMember, Name("Combat steps")]
    public bool CombatSteps = true;

    [Description("Lets a moving bot briefly stop to take a shot.")]
    [DataMember, Name("Pause to fire")]
    public bool FirePauses = true;

    [Description("Lets a bot briefly expose itself at the edge of cover to check an enemy's position.")]
    [DataMember, Name("Peek from cover")]
    public bool CornerPeeks = true;

    [Description("Lets bots lean or move their head during a fight to vary how they expose themselves.")]
    [DataMember, Name("Combat head movement")]
    public bool CombatLeans = true;

    [Description("Lets a bot follow an enemy it just saw disappear around a corner.")]
    [DataMember, Name("Pursue around a corner")]
    public bool CornerChases = true;

    [Description("Lets a pursuing bot fire a short burst as it rounds the corner where it just lost sight of the enemy.")]
    [DataMember, Name("Prefire during a corner chase")]
    public bool CornerPrefire = true;

    [Description("A bot holding still can watch the corner or direction where it last saw or heard an enemy.")]
    [DataMember, Name("Watch known approaches")]
    public bool WatchApproach = true;

    [Description("Lets a bot step aside or adjust its stance when cover blocks its view of a likely approach.")]
    [DataMember, Name("Step or stand to see an approach")]
    public bool OpenAngles = true;

    [Description("A bot sprinting away from danger can weave from side to side where the path is clear.")]
    [DataMember, Name("Weave during retreats")]
    public bool RetreatWeave = true;

    [Description("Lets a bot jump during eligible combat moves when it has room to take off and land.")]
    [DataMember, Name("Tactical jumps")]
    public bool TacticalJumps = true;

    [Description("Lets a bot leave its current outdoor fighting position and try another one.")]
    [DataMember, Name("Relocate outdoors")]
    public bool Relocation = true;

    [Description("Lets a bot bait a reaction from cover with a brief peek or the sound of handling a magazine.")]
    [DataMember, Name("Feint at cover")]
    public bool CoverFeints = true;

    [Description("Lets a bot pass up a fight or withdraw when the odds turn against it.")]
    [DataMember, Name("Avoid unfavorable fights")]
    public bool AvoidConflicts = true;

    [Description("Bots remember how their own moves worked during this encounter. Similar outcomes can influence their next choice.")]
    [DataMember, Name("Use local tactical outcomes")]
    public bool LearnOutcomes = true;

    [Description("Lets local lighting affect how quickly a bot first spots an opponent.")]
    [DataMember, Name("Account for local light at first contact")]
    public bool LightBasedDetection = true;

    [Description("Seconds a bot can reuse its last check of the surroundings before sampling again.")]
    [DataMember, Name("Environment sample lifetime (seconds)"), MinMax(.1f, 2f, 100f)]
    public float Refresh = .5f;

    [Description("Distance a bot can move in metres before it needs to check its surroundings again.")]
    [DataMember, Name("Movement before resampling (meters)"), MinMax(.1f, 3f, 100f)]
    public float Movement = 1f;

    [Description("How far above the bot, in metres, to look for a ceiling when assessing overhead cover.")]
    [DataMember, Name("Ceiling probe distance (meters)"), MinMax(2f, 30f, 1f)]
    public float CeilingDistance = 20f;
}
