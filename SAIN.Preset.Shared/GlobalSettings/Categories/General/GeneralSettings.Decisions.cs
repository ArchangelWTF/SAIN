using System.Collections.Generic;
using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;
using SAIN.Preset.Shared.Models.Preset.Personalities;

namespace SAIN.Preset.Shared.GlobalSettings.Categories.General;

public partial class GeneralSettings
{
    [Description("Gives a PMC a steadier opening shot against an AI opponent that has yet to notice it.")]
    [DataMember, Category("Combat tactics"), Name("Steady the first shot against an unaware AI")]
    public bool TacticalOpeningShot = true;

    [Description("Before firing at a hidden contact, the bot checks whether cover blocks the shot from its muzzle.")]
    [DataMember, Category("Combat tactics"), Name("Check cover between the muzzle and a hidden contact")]
    public bool CheckManualFireGeometry = true;

    [Description("Helps a bot keep its treatment posture while its hands are busy with medicine.")]
    [DataMember, Category("Combat tactics"), Name("Protect posture while treating injuries")]
    public bool ProtectMedicalPosture = true;

    [Description("Lets bots use the surgery kits they carry and reconsider treatment when a threat appears.")]
    [DataMember, Category("Combat tactics"), Name("Use equipped surgery kits and assess contact before continuing")]
    public bool TacticalSurgery = true;

    [Description("After a fight, the bot can get to cover, treat injuries, reload or rejoin its squad leader.")]
    [DataMember, Name("Recover after contact")]
    public bool RecoverAfterContact = true;

    [Description("Lets a bot react to a squadmate's death when it witnesses the loss.")]
    [DataMember, Name("React to a witnessed squadmate death")]
    public bool ReactToSquadLoss = true;

    [Description("A free squadmate can watch for danger while another heals or reloads.")]
    [DataMember, Name("Watch for a squadmate who is healing or reloading")]
    public bool CoverBusySquadmate = true;

    [Description("Checks that a first-aid item has usable charges and avoids repeating a treatment that cannot help.")]
    [DataMember, Category("Combat tactics"), Name("Check first-aid charges and treatment repeats")]
    public bool UseTacticalFirstAid = true;

    [Description("In autumn and winter, bots reject bushes that offer too little protection to use as cover.")]
    [DataMember, Category("Combat tactics"), Name("Reject unprotected foliage in autumn and winter")]
    public bool FilterSeasonalFoliage = true;

    [Description("Lets a bot abandon its current cover when hits confirm the position is exposed.")]
    [DataMember, Category("Combat tactics"), Name("Leave exposed cover after confirmed hits")]
    public bool LeaveSpottedCover = true;

    [Description(
        "Keeps warnings and errors in the SAIN log. If the raid journal is enabled, it still writes raid boundaries, configuration and a summary. Turn off to use the selected log level."
    )]
    [DataMember, Category("Diagnostics"), Name("Quiet mode")]
    public bool QuietLogging = true;

    [Description(
        "Warnings logs warnings and errors. Info adds action requests and what actually happened. Debug also records decisions, refusal reasons and sampled measurements. Quiet mode takes priority. BepInEx can further filter its own output."
    )]
    [DataMember, Category("Diagnostics"), Name("Log level")]
    public DiagnosticLogLevel LogLevel = DiagnosticLogLevel.Warnings;

    [Description("Saves a JSONL file for each raid under BepInEx/SAIN/TacticalJournal. Its detail depends on Quiet mode and Log level.")]
    [DataMember, Category("Diagnostics"), Name("Write tactical observations to a per-raid journal")]
    public bool WriteTacticalJournal = false;

    [Description("Lets Satellite show and record confirmed bot actions, including brief gestures and magazine changes.")]
    [DataMember, Category("Diagnostics"), Name("Record essential tactical events")]
    public bool RecordEssentialTactics = true;

    [Description(
        "Includes essential events for Satellite. When the tactical journal is active, each shot also records the bot's current combat decision."
    )]
    [DataMember, Category("Diagnostics"), Name("Record extended tactical events")]
    public bool RecordExtendedTactics = false;

    [Description(
        "Allows an external CPU sampler to measure the game process and its Unity main thread during the raid. Writes the capture session to BepInEx/SAIN/Performance."
    )]
    [DataMember, Category("Diagnostics"), Name("Record a session for external CPU sampling")]
    public bool CaptureTacticalCpu = false;

    [Description("Lets the bot try to get moving again if it stops making progress during a tactic.")]
    [DataMember, Category("Combat tactics"), Name("Recover stalled tactical movement")]
    public bool RecoverTacticalMovement = true;

    [Description(
        "If ordinary movement recovery fails, lets a stuck bot move a short distance to a new position out of the player's sight."
    )]
    [DataMember, Category("Combat tactics"), Name("Allow short out-of-sight reposition for a stalled bot")]
    public bool AllowTacticalReposition = false;

    [Description("Keeps the bot's weapon raised for a while after a fight ends.")]
    [DataMember, Category("Combat tactics"), Name("Hold weapon ready after fighting")]
    public bool HoldPostCombatReady = true;

    [Description("How many seconds the bot keeps its weapon ready after fighting.")]
    [DataMember, Category("Combat tactics"), Name("Post-combat ready time (seconds)"), MinMax(1f, 60f)]
    public float PostCombatReadySeconds = 25f;

    [Description("Lets bots use spoken tactical callouts to their squadmates.")]
    [DataMember, Category("Combat tactics"), Name("Allow tactical squad callouts")]
    public bool TacticalSquadCallouts = false;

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

    [Description(
        "When an enemy disappears, a bot can try another promising move, such as flanking instead of holding the same angle every time."
    )]
    [DataMember, Category("Combat tactics"), Name("Vary hidden contact decisions")]
    public bool UseDecisionVariety = true;

    [Description("Higher values give lower-ranked moves a better chance after the enemy disappears. Set to 0 to turn off this variation.")]
    [DataMember, Category("Combat tactics"), Name("Hidden choice intensity"), MinMax(0f, 3f)]
    public float HiddenChoiceIntensity = 1f;

    [Description("Occasionally lets a bot choose its second or third choice when several moves would work.")]
    [DataMember, Category("Combat tactics"), Name("Allow occasional tactical mistakes")]
    public bool AllowTacticalMistakes = true;

    [Description("Chance for a bot of this personality to pick a less promising move. A value of 0.1 means 10% before the multiplier.")]
    [DataMember, Category("Combat tactics"), Name("Mistake chances by personality")]
    public Dictionary<EPersonality, float> TacticalMistakeChances = new()
    {
        [EPersonality.Timmy] = .12f,
        [EPersonality.Wreckless] = .08f,
        [EPersonality.Coward] = .06f,
        [EPersonality.Normal] = .05f,
        [EPersonality.Chad] = .04f,
        [EPersonality.Rat] = .03f,
        [EPersonality.SnappingTurtle] = .03f,
        [EPersonality.GigaChad] = .02f,
    };

    [Description("Scales every personality's mistake chance. Use 0 to remove these mistakes or 2 to double their chances.")]
    [DataMember, Category("Combat tactics"), Name("Mistake chance multiplier"), MinMax(0f, 3f)]
    public float TacticalMistakeMultiplier = 1f;

    [Description(
        "After losing sight of an enemy, the bot weighs pushing, holding, flanking, searching, throwing a grenade or falling back."
    )]
    [DataMember, Category("Combat tactics"), Name("Hidden contact tactics")]
    public bool UseHiddenContactTactics = true;

    [Description("While the enemy is in sight, the bot weighs returning fire, taking cover and closing the distance.")]
    [DataMember, Category("Combat tactics"), Name("Visible contact tactics")]
    public bool UseVisibleContactTactics = true;

    [Description("Raise this to favor advancing on the enemy's last known position.")]
    [DataMember, Category("Combat tactics"), Name("Hidden push weight"), MinMax(0f, 3f, 100f)]
    public float HiddenPushWeight = 1f;

    [Description("Raise this to favor a grenade throw toward an unseen enemy when a throw is possible.")]
    [DataMember, Category("Combat tactics"), Name("Hidden grenade weight"), MinMax(0f, 3f, 100f)]
    public float HiddenGrenadeWeight = 1f;

    [Description("Raise this to favor holding position and waiting for the enemy to reappear.")]
    [DataMember, Category("Combat tactics"), Name("Hidden hold weight"), MinMax(0f, 3f, 100f)]
    public float HiddenHoldWeight = 1f;

    [Description("Raise this to favor approaching an unseen enemy from another angle.")]
    [DataMember, Category("Combat tactics"), Name("Hidden flank weight"), MinMax(0f, 3f, 100f)]
    public float HiddenFlankWeight = 1f;

    [Description("Raise this to favor searching the area where the bot last detected the enemy.")]
    [DataMember, Category("Combat tactics"), Name("Hidden search weight"), MinMax(0f, 3f, 100f)]
    public float HiddenSearchWeight = 1f;

    [Description("Raise this to favor pulling back after the bot loses sight of an enemy.")]
    [DataMember, Category("Combat tactics"), Name("Hidden fallback weight"), MinMax(0f, 3f, 100f)]
    public float HiddenFallBackWeight = 1f;

    [Description("Raise this to favor returning fire when the bot can see its opponent.")]
    [DataMember, Category("Combat tactics"), Name("Visible return-fire weight"), MinMax(0f, 3f, 100f)]
    public float VisibleShootWeight = 1f;

    [Description("Raise this to make taking cover a more likely choice while the enemy is visible.")]
    [DataMember, Category("Combat tactics"), Name("Visible cover weight"), MinMax(0f, 3f, 100f)]
    public float VisibleCoverWeight = 1f;

    [Description("Raise this to favor closing the distance to a visible enemy within the push range.")]
    [DataMember, Category("Combat tactics"), Name("Visible push weight"), MinMax(0f, 3f, 100f)]
    public float VisiblePushWeight = 1f;

    [Description(
        "How close a visible enemy must be, in metres, for the bot to consider pushing. A higher value allows pushes from farther away."
    )]
    [DataMember, Category("Combat tactics"), Name("Visible push maximum distance"), MinMax(3f, 50f, 1f)]
    public float VisiblePushDistance = 25f;

    [Description("How many seconds the bot sticks with a cover choice while the enemy is visible.")]
    [DataMember, Category("Combat tactics"), Name("Cover choice memory"), MinMax(.5f, 8f, 10f)]
    public float VisibleCoverMemory = 3f;

    [Description("Briefly keeps the bot focused on the angle where a nearby enemy just disappeared.")]
    [DataMember, Category("Combat tactics"), Name("Keep the last seen angle")]
    public bool KeepLastSeenAngle = true;

    [Description("Enemies within this many metres use the close-range delay after they disappear.")]
    [DataMember, Category("Combat tactics"), MinMax(1f, 20f, 1f)]
    public float SightCloseDistance = 8f;

    [Description("How many seconds the bot keeps its previous decision when a close enemy slips out of sight.")]
    [DataMember, Category("Combat tactics"), MinMax(.1f, 2f, 10f)]
    public float SightCloseDuration = .8f;

    [Description("Beyond this distance in metres, losing sight releases the previous visible-contact decision immediately.")]
    [DataMember, Category("Combat tactics"), MinMax(1f, 80f, 1f)]
    public float SightMaxDistance = 45f;

    [Description("How many seconds the bot holds its decision when it loses sight of an enemy between the close and maximum distances.")]
    [DataMember, Category("Combat tactics"), MinMax(.1f, 2f, 10f)]
    public float SightMediumDuration = 1.5f;
}
