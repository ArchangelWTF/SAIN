using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;

namespace SAIN.Preset.Shared.GlobalSettings.Categories.General;

public partial class DoorSettings
{
    [Description("Lets a bot close an open door if its panel is blocking the route.")]
    [DataMember, Category("Door interactions"), Name("Close doors to clear a route")]
    public bool CloseBlockingDoors = false;

    [Description("Seconds a bot leaves a door open after a teammate opens it, giving the squad time to pass.")]
    [DataMember, Category("Door interactions"), Name("Squad open grace"), MinMax(1f, 30f)]
    public float DoorOpenGrace = 6f;

    [Description("A bot waits before closing a door if someone is within this many metres of the doorway.")]
    [DataMember, Category("Door interactions"), Name("Occupied doorway radius"), MinMax(.75f, 3f)]
    public float DoorOccupiedRadius = 1.5f;

    [Description("Seconds to wait after a failed attempt to close a blocking door before trying again.")]
    [DataMember, Category("Door interactions"), Name("Failed close cooldown"), MinMax(2f, 60f)]
    public float DoorCloseRetry = 10f;

    [Description("Lets a bot finish a door interaction that has stopped progressing so the door can be used again.")]
    [DataMember, Category("Door interactions"), Name("Recover frozen interactions")]
    public bool RecoverFrozenDoors = true;

    [Description("How long an interaction must appear stalled, in seconds, before the bot starts checking the door.")]
    [DataMember, Category("Door interactions"), Name("Door suspicion delay"), MinMax(.75f, 5f)]
    public float DoorSuspicionDelay = 1.2f;

    [Description("Seconds a door's angle must stay still before the bot can treat it as frozen.")]
    [DataMember, Category("Door interactions"), Name("Door angle stability interval"), MinMax(.25f, 2f)]
    public float DoorStableDuration = .5f;

    [Description("Seconds between checks of a possibly stuck door's position.")]
    [DataMember, Category("Door interactions"), Name("Door sample interval"), MinMax(.1f, .5f)]
    public float DoorSampleInterval = .25f;

    [Description("Seconds to allow a door animation to finish before treating it as stuck.")]
    [DataMember, Category("Door interactions"), Name("Door animation grace"), MinMax(4f, 15f)]
    public float DoorAnimationGrace = 8f;

    [Description("Seconds the bot waits for an unclear door interaction before reconsidering its route.")]
    [DataMember, Category("Door interactions"), Name("Door uncertainty limit"), MinMax(3f, 15f)]
    public float DoorUncertaintyLimit = 5f;

    [Description("Lets a bot correct a door panel that has swung into the route and blocked it.")]
    [DataMember, Category("Door interactions"), Name("Correct reversed door leaves")]
    public bool CorrectDoorMotion = true;

    [Description("When there is room on the other side, lets a door swing away from the bot opening it.")]
    [DataMember, Category("Door interactions"), Name("Push away from bots")]
    public bool DoorPushAway = true;

    [Description("Makes the swung-open door panel an obstacle so bots can plan paths around it.")]
    [DataMember, Category("Door interactions"), Name("Carve open door leaves")]
    public bool CarveOpenDoorLeaves = true;

    [Description("Seconds a bot must stay stuck before it tries to free itself from a jammed door.")]
    [DataMember, Category("Door interactions"), Name("Door jam delay"), MinMax(.75f, 5f)]
    public float DoorJamDelay = 1.5f;

    [Description("How far away, in metres, the bot looks for an open door panel that may be blocking it.")]
    [DataMember, Category("Door interactions"), Name("Reversed leaf distance"), MinMax(.5f, 2f)]
    public float DoorLeafDistance = 1.2f;

    [Description("Seconds the corrected door swing takes to finish.")]
    [DataMember, Category("Door interactions"), Name("Door correction duration"), MinMax(.25f, 2f)]
    public float DoorSwingDuration = .5f;

    [Description("Minimum clearance in metres around a human player before a bot can correct door movement.")]
    [DataMember, Category("Door interactions"), Name("Human clearance"), MinMax(1.5f, 4f)]
    public float DoorHumanClearance = 2.5f;

    private void ValidateMaintenance()
    {
        DoorOpenGrace = Bounded(DoorOpenGrace, 1, 30, 6);
        DoorOccupiedRadius = Bounded(DoorOccupiedRadius, .75f, 3, 1.5f);
        DoorCloseRetry = Bounded(DoorCloseRetry, 2, 60, 10);
        DoorSuspicionDelay = Bounded(DoorSuspicionDelay, .75f, 5, 1.2f);
        DoorSampleInterval = Bounded(DoorSampleInterval, .1f, .5f, .25f);
        DoorStableDuration = Bounded(DoorStableDuration, System.Math.Max(.25f, DoorSampleInterval), 2, .5f);
        DoorAnimationGrace = Bounded(DoorAnimationGrace, 4, 15, 8);
        DoorUncertaintyLimit = Bounded(DoorUncertaintyLimit, System.Math.Max(3, DoorSuspicionDelay + DoorStableDuration), 15, 5);
        DoorJamDelay = Bounded(DoorJamDelay, .75f, 5, 1.5f);
        DoorLeafDistance = Bounded(DoorLeafDistance, .5f, 2, 1.2f);
        DoorSwingDuration = Bounded(DoorSwingDuration, .25f, 2, .5f);
        DoorHumanClearance = Bounded(DoorHumanClearance, 1.5f, 4, 2.5f);
    }
}
