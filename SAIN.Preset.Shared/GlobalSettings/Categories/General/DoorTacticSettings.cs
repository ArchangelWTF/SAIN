using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;
using SAIN.Preset.Shared.Tactics;

namespace SAIN.Preset.Shared.GlobalSettings.Categories.General;

[DataContract]
public class DoorTacticSettings : SAINSettingsBase<DoorTacticSettings>, ISAINSettings
{
    [DataMember]
    [Name("Door Tactics Enabled")]
    [Description(
        "Master switch. When the enemy was last known inside a room behind a nearby door, GigaChad/Chad/SnappingTurtle/Rat bots use door tactics."
    )]
    public bool Enabled = true;

    [Description("How close the bot must be to the doorway, in metres, to consider a door tactic.")]
    [DataMember, Name("Maximum distance to the door (m)"), MinMax(2f, 15f)]
    public float ApproachDoorDistance = 8f;

    [Description("How close the enemy's last known position must be to the door, in metres.")]
    [DataMember, Name("Maximum contact distance from the door (m)"), MinMax(2f, 25f)]
    public float ApproachContactDistance = 12f;

    [Description("Seconds the enemy must be out of sight before the bot can start a doorway approach.")]
    [DataMember, Name("Delay after losing sight (s)"), MinMax(.5f, 5f)]
    public float ApproachUnseenDelay = 1.5f;

    [Description("Oldest enemy information, in seconds, the bot will still use to plan a combat doorway approach.")]
    [DataMember, Name("Maximum combat contact age (s)"), MinMax(3f, 120f)]
    public float ApproachContactLifetime = 60f;

    [Description("Seconds allowed to reach the next position in the door tactic before abandoning that move.")]
    [DataMember, Name("Time to reach the next door position (s)"), MinMax(3f, 20f)]
    public float ApproachMoveLimit = 12f;

    [Description("Lets the bot bait a reaction at the doorway before entering an enemy's room.")]
    [DataMember, Name("Allow feints during room entry")]
    public bool RoomClearAllowsFeints = true;

    [Description("Lets a searching bot try a feint before entering the room it wants to check.")]
    [DataMember, Name("Allow feints while searching a room")]
    public bool SearchRoomClearAllowsFeints = true;

    [Description("Lets a bot waiting beside the door bait the enemy into coming out.")]
    [DataMember, Name("Allow feints while holding a door")]
    public bool RoomTrapAllowsFeints = true;

    [Description("Lets a squad claim a doorway so two teammates avoid starting competing door actions there.")]
    [DataMember, Name("Reserve doors within a squad")]
    public bool ReservationsEnabled = true;

    [Description("Seconds between renewals while a squadmate is still using its reserved door.")]
    [DataMember, Name("Door reservation renewal interval (s)"), MinMax(.1f, 1f)]
    public float ReservationRenewInterval = .5f;

    [Description("How many seconds a bot waits before checking a door already claimed by a teammate.")]
    [DataMember, Name("Retry a teammate's busy door after (s)"), MinMax(.5f, 10f)]
    public float ReservationBusyRetry = 2f;

    [Description("How many seconds a door stays claimed without a renewal from its owner.")]
    [DataMember]
    [Name("Door reservation duration")]
    [MinMax(1f, 300f)]
    public float ReservationDuration = 150f;

    [Description("Percentage chance to kick a suitable door during a planned entry.")]
    [DataMember, Name("Prepared entry kick chance (%)"), MinMax(0f, 100f)]
    public float EntryPreparedChance = 40f;

    [Description("Percentage chance to kick a suitable door while rushing an enemy.")]
    [DataMember, Name("Rush entry kick chance (%)"), MinMax(0f, 100f)]
    public float EntryRushChance = 50f;

    [Description("Percentage chance to kick a suitable door that blocks the bot's retreat.")]
    [DataMember, Name("Retreat entry kick chance (%)"), MinMax(0f, 100f)]
    public float EntryRetreatChance = 60f;

    [Description("Percentage chance to kick a suitable door while searching for an enemy that is out of sight.")]
    [DataMember, Name("Search entry kick chance (%)"), MinMax(0f, 100f)]
    public float EntrySearchChance = 15f;

    [Description("Percentage chance to kick a suitable door while moving to engage or changing cover.")]
    [DataMember, Name("Moving entry kick chance (%)"), MinMax(0f, 100f)]
    public float EntryMoveChance = 10f;

    [Description("Minimum percentage of stamina a bot needs before it will try a door kick.")]
    [DataMember, Name("Minimum stamina for a door kick (%)"), MinMax(20f, 80f)]
    public float EntryMinimumStamina = 35f;

    [Description("Seconds allowed to get through the doorway after kicking it.")]
    [DataMember, Name("Time to cross after a kick (seconds)"), MinMax(1f, 5f)]
    public float EntryCrossingLimit = 3.5f;

    [Description("Seconds before a bot can try another kick on the same door.")]
    [DataMember, Name("Retry same door after (seconds)"), MinMax(10f, 120f)]
    public float EntryRetry = 10f;

    [DataMember]
    [Name("Jump Peek")]
    [Description(
        "GigaChad/Chad: from the corridor, bunny hop out in front of the doorway, snap a look into the room and bunny hop straight back. A shut door is opened first from beside the frame. PMCs only - bosses and followers use the run-by or a step peek."
    )]
    public bool JumpPeek = true;

    [DataMember]
    [Name("Fake Grenade")]
    [Description(
        "GigaChad/Chad at the door frame: draw a grenade (the sound is the bait) and put it away the moment it is in hand. Only when the room enemy was heard/located within 60s and is within 14m of the door, and only from real cover (no known enemy has line of sight, indoors or boxed in, not under fire); running footsteps cancel it at any point. If the enemy rushes out before the gun is back up, the bot retreats to cover."
    )]
    public bool FakeGrenade = true;

    [DataMember]
    [Name("Fake Heal / Stim")]
    [Description(
        "GigaChad/Chad at the door frame: start a heal (only when actually hurt) or a stim injection and cancel it the moment the item is in hand (0.3-0.4s cap), so it never actually goes in. Same conditions as the fake grenade; running footsteps cancel it."
    )]
    public bool FakeHeal = true;

    [Description("Lets a bot pretend to use a stimulant to draw an opponent out at a door.")]
    [DataMember, Name("Allow stimulant feints")]
    public bool FakeStimulators = true;

    [Description("When both medical and stimulant feints are available, this is the percentage chance to choose the medical one.")]
    [DataMember, Name("Medical preference when both feints are available (%)"), MinMax(0f, 100f)]
    public float FakeMedicalPreference = 50f;

    [DataMember]
    [Name("Room Trap")]
    [Description(
        "GigaChad/SnappingTurtle stack beside the door and hold it (the door is left as it is). Rat holds beside the door silently."
    )]
    public bool RoomTrap = true;

    [DataMember]
    [Name("Hold Stance Holds The Door")]
    [Description(
        "When the hidden-enemy decision picks 'hold' and the enemy is in a room behind a door close by (bot within 8m of it), any bot holds that door from beside the frame (room trap; Rat low and silent) instead of freezing in the open. Needs Room Trap on."
    )]
    public bool HoldStanceDoorTrap = true;

    [DataMember]
    [Name("Emergency Retreat Distance")]
    [Description(
        "Meters. Right after a fake grenade/heal, if the enemy comes closer than this before the gun is back up, the bot retreats instead of fighting."
    )]
    [MinMax(3f, 20f, 1f)]
    public float EmergencyRetreatDistance = 10f;

    [Description("Lets the bot interrupt a doorway gesture and react when a nearby threat demands its attention.")]
    [DataMember, Name("Interrupt door gestures on contact")]
    public bool EmergencyInterruptions = true;

    [Description("Maximum age in seconds of a sound that can still interrupt the doorway action.")]
    [DataMember, Name("Recent door sound age (seconds)"), MinMax(.1f, 2f, .1f)]
    public float EmergencySoundAge = 1.2f;

    [Description("Maximum distance in metres from the door at which a recent sound can interrupt the tactic.")]
    [DataMember, Name("Recent sound distance from the door (meters)"), MinMax(1f, 10f, .5f)]
    public float EmergencySoundDoorDistance = 7f;

    [Description("Maximum route length in metres the bot will accept when recovering from a door interruption.")]
    [DataMember, Name("Maximum door recovery path length (meters)"), MinMax(1f, 8f, .5f)]
    public float EmergencyMaxPath = 5f;

    [Description("Maximum seconds the interruption can take before the bot gives up the recovery action.")]
    [DataMember, Name("Maximum door interruption duration (seconds)"), MinMax(.5f, 5f, .1f)]
    public float EmergencyDuration = 3f;

    [Description("Seconds the bot waits to settle after a doorway interruption.")]
    [DataMember, Name("Door interruption stabilization (seconds)"), MinMax(0f, 1f, .1f)]
    public float EmergencyStabilization = .5f;

    [DataMember]
    [Name("Squad And Flank Checks")]
    [Description(
        "One bot per door; abort if a teammate is inside the room or pushing through the door, or if another enemy shows up on the bot's side (flank)."
    )]
    public bool SquadChecks = true;

    [DataMember]
    [Name("Door interruption sound distance")]
    [Description("Maximum distance in meters for a recently heard third party to interrupt a door tactic. Zero disables this sound check.")]
    [MinMax(0f, 40f, 1f)]
    public float ThirdPartySoundDistance = 25f;

    [DataMember]
    [Name("Door interruption sound age")]
    [Description("How many seconds a personal sound observation can interrupt a door tactic.")]
    [MinMax(0.1f, 5f, 0.1f)]
    public float ThirdPartySoundAge = 3f;

    [DataMember]
    [Name("Close gunfire observation age")]
    [Description("How many seconds a nearby gunshot can interrupt a door tactic, even on the room side.")]
    [MinMax(0.1f, 5f, 0.1f)]
    public float CloseGunfireAge = 2f;

    [DataMember]
    [Name("Close Gunfire Abort Distance")]
    [Description(
        "Meters. If anyone other than the enemy in the room is heard shooting closer than this, the bot drops the door and deals with it. 0 = off."
    )]
    [MinMax(0f, 40f, 1f)]
    public float CloseGunfireDistance = 12f;

    [DataMember]
    [Name("Resume After Third Party")]
    [Description(
        "After a door tactic was dropped because of a third party (shot at, flanked, close gunfire, target switched), the bot goes back to the same door once that's dealt with, without re-rolling the chance."
    )]
    public bool ResumeAfterThirdParty = true;

    [DataMember]
    [Name("Resume Window")]
    [Description(
        "Seconds. How long after dropping the door the bot may still come back to it (the room enemy may have been last heard up to this long ago)."
    )]
    [MinMax(1f, 180f, 1f)]
    public float ResumeWindow = 90f;

    [DataMember]
    [Name("Squad Roles")]
    [Description(
        "When a bot starts a door tactic, the nearest teammate who knows the same enemy takes Overwatch (holds a cross angle on the door from the other side) and the next one takes Rear Guard (watches behind the group)."
    )]
    public bool SquadRoles = true;

    [DataMember]
    [Name("Squad Role Max Distance")]
    [Description("Meters. Teammates farther than this from the door are not given a role.")]
    [MinMax(5f, 40f, 1f)]
    public float SquadRoleMaxDistance = 20f;

    [Description("Maximum number of squadmates that can support the bot working a doorway.")]
    [DataMember, Name("Maximum door supports"), MinMax(1, 2, 1)]
    public int SquadRoleLimit = 2;

    [Description("Seconds a teammate has to accept a support role at the door.")]
    [DataMember, Name("Door support offer duration"), MinMax(.5f, 5f, 10f)]
    public float SquadRoleOfferLifetime = 3f;

    [Description("Maximum seconds a teammate stays assigned to support that door tactic.")]
    [DataMember, Name("Maximum door support duration"), MinMax(3f, 300f, 1f)]
    public float SquadRoleDuration = 150f;

    [DataMember]
    [Name("GigaChad Chance")]
    [Description("Percent. Chance a GigaChad (skilled player) uses a door tactic when one is possible.")]
    [MinMax(0f, 100f, 1f)]
    public float GigaChadChance = 60f;

    [DataMember]
    [Name("Chad Chance")]
    [Description("Percent. Chance a Chad (aggressive) uses a jump peek when one is possible.")]
    [MinMax(0f, 100f, 1f)]
    public float ChadChance = 35f;

    [DataMember]
    [Name("SnappingTurtle Chance")]
    [Description("Percent. Chance a SnappingTurtle (camper) traps the room: holds the door from beside the frame.")]
    [MinMax(0f, 100f, 1f)]
    public float SnappingTurtleChance = 60f;

    [DataMember]
    [Name("Rat Chance")]
    [Description("Percent. Chance a Rat waits silently beside the door for the enemy to come out.")]
    [MinMax(0f, 100f, 1f)]
    public float RatChance = 50f;

    [DataMember]
    [Name("GigaChad Peek vs Trap")]
    [Description("Percent. When a GigaChad could either jump peek or trap the room, chance it picks the jump peek.")]
    [MinMax(0f, 100f, 1f)]
    public float GigaChadPeekChance = 55f;

    [DataMember]
    [Name("GigaChad Fake Trick Chance")]
    [Description("Percent. After a GigaChad jump peek: chance of a fake grenade (or a fake heal if hurt and no grenade trick).")]
    [MinMax(0f, 100f, 1f)]
    [DifficultyValue("DoorFakeGrenade.Chances.GigaChad", DifficultyScale.Chance)]
    public float GigaChadFakeTrickChance = 40f;

    [DataMember]
    [Name("Chad Fake Trick Chance")]
    [Description("Percent. After a Chad jump peek: chance of a fake grenade (or a fake heal if hurt and no grenade trick).")]
    [MinMax(0f, 100f, 1f)]
    [DifficultyValue("DoorFakeGrenade.Chances.Chad", DifficultyScale.Chance)]
    public float ChadFakeTrickChance = 20f;

    [Description("Percentage chance for a bot with the Normal personality to try a feint at a door.")]
    [DataMember, Name("Normal door feint chance (%)"), MinMax(0f, 100f, 1f)]
    [DifficultyValue("DoorFakeGrenade.Chances.Normal", DifficultyScale.Chance)]
    public float NormalFakeTrickChance = 10f;

    [DataMember]
    [Name("GigaChad Trap Fake Heal Chance")]
    [Description("Percent. While a GigaChad holds a trapped room, chance of a fake heal (only when actually hurt).")]
    [MinMax(0f, 100f, 1f)]
    public float GigaChadTrapFakeHealChance = 30f;

    [DataMember]
    [Name("Chance Multiplier")]
    [Description("Multiplies every personality's chance to start a door tactic. Raise it to see tactics more often while testing.")]
    [MinMax(0f, 3f, 10f)]
    public float ChanceMultiplier = 1f;

    [DataMember]
    [Name("Room Clear")]
    [Description(
        "Going into the enemy's room instead of creeping through the doorway muzzle first (players wait in the corner for that): stack beside the frame, open it from the side, 0-2 fake grenade draws mixed in (someone running out cancels), then a real grenade and the dash right after its blast, or straight a short hard dash inside. The bot never throws where its own blast could reach it and waits for the real explosion."
    )]
    public bool RoomClear = true;

    [DataMember]
    [Name("Room Clear Chance (GigaChad/Chad)")]
    [Description("Percent. When a GigaChad/Chad starts a door tactic, chance it clears the room instead of peek/trap.")]
    [MinMax(0f, 100f, 1f)]
    public float RoomClearChance = 45f;

    [DataMember]
    [Name("Room Clear Chance Wreckless")]
    [Description("Percent. Chance a Wreckless clears a room with an enemy behind a nearby door (its only door tactic).")]
    [MinMax(0f, 100f, 1f)]
    public float RoomClearWrecklessChance = 60f;

    [DataMember]
    [Name("Room Clear Chance Normal")]
    [Description("Percent. Chance a Normal bot clears a room with an enemy behind a nearby door.")]
    [MinMax(0f, 100f, 1f)]
    public float RoomClearNormalChance = 25f;

    [DataMember]
    [Name("Search: Clear The Room First")]
    [Description(
        "When SAIN chooses to search a room behind a door, the bot can use the room entry plan. Applies to any personality that searches, within the configured search contact age."
    )]
    public bool SearchRoomClear = true;

    [DataMember]
    [Name("Search: Clear The Room Chance")]
    [Description("Percent chance per door. The same chance applies throughout the search contact window.")]
    [MinMax(0f, 100f, 1f)]
    public float SearchRoomClearChance = 70f;

    [DataMember]
    [Name("Search: Max Info Age (s)")]
    [Description("Seconds since the enemy was last seen/heard. Older than this the search no longer assumes he is still in that room.")]
    [MinMax(25f, 300f, 1f)]
    public float SearchRoomClearMaxInfoAge = 120f;

    [DataMember]
    [Name("Room Clear Real Grenade Chance")]
    [Description(
        "Percent, when the bot has a grenade; the situation (he went quiet, sits deep in the room) raises it, 0 means never. Otherwise (or when unsafe) it dashes in without one - possibly after a fake."
    )]
    [MinMax(0f, 100f, 1f)]
    public float RoomClearGrenadeChance = 55f;

    [DataMember]
    [Name("Run-By Peek Chance")]
    [Description(
        "Percent. Instead of the jump peek: sprint along the corridor straight past the open doorway glancing in, turn around, run past it once more back to the frame, then settle in. Always used when a jump isn't safe there (low ceiling, step/stairs)."
    )]
    [MinMax(0f, 100f, 1f)]
    public float RunByChance = 40f;

    [DataMember]
    [Name("Step Peeks After Jump Peek")]
    [Description(
        "After the jump peek, 2-3 quick short steps into the doorway line and back alternating stance and the corner of the room being checked, before holding. Only when the door is open."
    )]
    public bool StepPeek = true;

    [Description("Lets a bot watching a doorway shift a short distance to get a clearer view.")]
    [DataMember]
    [Name("Adjust the position while watching a door")]
    public bool HoldStepToOpenAngle = true;

    [Description("Farthest the bot can shift, in metres, to see past the door frame.")]
    [DataMember]
    [Name("Maximum observation adjustment")]
    [MinMax(0.3f, 4f, 0.1f)]
    public float HoldStepToOpenAngleMax = 2.4f;

    [DataMember]
    [Name("TEST MODE: All PMCs Use GigaChad Tactics")]
    [Description(
        "For testing only. Every PMC plans door tactics as a GigaChad (peek / trap / fakes) and the start chance is 100%. Turn it off for normal play."
    )]
    public bool TestModeAllPmcGigaChad = false;

    [DataMember]
    [Name("Diagnostic Logs")]
    [Description("Writes [DoorTactic] lines to BepInEx LogOutput.log: every tactic start, step change and result.")]
    public bool DiagnosticLogs = false;

    [DataMember]
    [Name("Verbose Logs")]
    [Description("Also logs why a nearby door was NOT used (rate limited). Noisy, for debugging only.")]
    public bool VerboseLogs = false;
}
