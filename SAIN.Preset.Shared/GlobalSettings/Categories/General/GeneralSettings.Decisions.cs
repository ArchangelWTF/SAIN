using System.Runtime.Serialization;
using System.Collections.Generic;
using SAIN.Preset.Shared.Attributes;
using SAIN.Preset.Shared.Models.Preset.Personalities;

namespace SAIN.Preset.Shared.GlobalSettings.Categories.General;

public partial class GeneralSettings
{
    [DataMember, Category("Combat tactics"), Name("Target priority")]
    public TacticalThreatSettings ThreatPriority = new();

    [DataMember, Category("Combat tactics"), Name("Repeated peeks")]
    public EncounterAngleSettings EncounterAngles = new();

    [DataMember, Category("Combat tactics"), Name("Moving to cover")]
    public TacticalCoverTravelSettings CoverTravel = new();

    [DataMember, Category("Combat tactics"), Name("Sights while moving")]
    public TacticalTravelAimSettings TravelAim = new();

    [DataMember, Category("Combat tactics"), Name("Opponent observations")]
    public TacticalOpponentSettings OpponentObservations = new();

    [DataMember, Category("Combat tactics"), Name("Heard opportunities")]
    public TacticalOpportunitySettings HeardOpportunities = new();

    [DataMember, Category("Combat tactics"), Name("Weapon lights and lasers")]
    public TacticalDeviceSettings TacticalDevices = new();

    [DataMember, Category("Combat tactics"), Name("Weapon profiles")]
    public TacticalLoadoutSettings TacticalLoadout = new();

    [DataMember, Category("Combat tactics"), Name("Fear and panic")]
    public TacticalFearSettings TacticalFear = new();

    [DataMember, Category("Combat tactics"), Name("Vary hidden contact decisions")]
    public bool UseDecisionVariety = true;

    [DataMember, Category("Combat tactics"), Name("Hidden choice intensity"), MinMax(0f, 3f)]
    public float HiddenChoiceIntensity = 1f;

    [DataMember, Category("Combat tactics"), Name("Allow occasional tactical mistakes")]
    public bool AllowTacticalMistakes = true;

    [DataMember, Category("Combat tactics"), Name("Mistake chances by personality")]
    public Dictionary<EPersonality, float> TacticalMistakeChances = new()
    {
        [EPersonality.Timmy] = .12f, [EPersonality.Wreckless] = .08f, [EPersonality.Coward] = .06f,
        [EPersonality.Normal] = .05f, [EPersonality.Chad] = .04f, [EPersonality.Rat] = .03f,
        [EPersonality.SnappingTurtle] = .03f, [EPersonality.GigaChad] = .02f
    };

    [DataMember, Category("Combat tactics"), Name("Mistake chance multiplier"), MinMax(0f, 3f)]
    public float TacticalMistakeMultiplier = 1f;

    [DataMember, Category("Combat tactics"), Name("Hidden contact tactics")]
    public bool UseHiddenContactTactics = true;

    [DataMember, Category("Combat tactics"), Name("Visible contact tactics")]
    public bool UseVisibleContactTactics = true;

    [DataMember, Category("Combat tactics"), Name("Hidden push weight"), MinMax(0f, 3f, 100f)]
    public float HiddenPushWeight = 1f;

    [DataMember, Category("Combat tactics"), Name("Hidden grenade weight"), MinMax(0f, 3f, 100f)]
    public float HiddenGrenadeWeight = 1f;

    [DataMember, Category("Combat tactics"), Name("Hidden hold weight"), MinMax(0f, 3f, 100f)]
    public float HiddenHoldWeight = 1f;

    [DataMember, Category("Combat tactics"), Name("Hidden flank weight"), MinMax(0f, 3f, 100f)]
    public float HiddenFlankWeight = 1f;

    [DataMember, Category("Combat tactics"), Name("Hidden search weight"), MinMax(0f, 3f, 100f)]
    public float HiddenSearchWeight = 1f;

    [DataMember, Category("Combat tactics"), Name("Hidden fallback weight"), MinMax(0f, 3f, 100f)]
    public float HiddenFallBackWeight = 1f;

    [DataMember, Category("Combat tactics"), Name("Visible return-fire weight"), MinMax(0f, 3f, 100f)]
    public float VisibleShootWeight = 1f;

    [DataMember, Category("Combat tactics"), Name("Visible cover weight"), MinMax(0f, 3f, 100f)]
    public float VisibleCoverWeight = 1f;

    [DataMember, Category("Combat tactics"), Name("Visible push weight"), MinMax(0f, 3f, 100f)]
    public float VisiblePushWeight = 1f;

    [DataMember, Category("Combat tactics"), Name("Visible push maximum distance"), MinMax(3f, 50f, 1f)]
    public float VisiblePushDistance = 25f;

    [DataMember, Category("Combat tactics"), Name("Cover choice memory"), MinMax(.5f, 8f, 10f)]
    public float VisibleCoverMemory = 3f;

    [DataMember, Category("Combat tactics"), Name("Keep the last seen angle")]
    public bool KeepLastSeenAngle = true;

    [DataMember, Category("Combat tactics"), MinMax(1f, 20f, 1f)]
    public float SightCloseDistance = 8f;

    [DataMember, Category("Combat tactics"), MinMax(.1f, 2f, 10f)]
    public float SightCloseDuration = .8f;

    [DataMember, Category("Combat tactics"), MinMax(1f, 80f, 1f)]
    public float SightMaxDistance = 45f;

    [DataMember, Category("Combat tactics"), MinMax(.1f, 2f, 10f)]
    public float SightMediumDuration = 1.5f;
}
