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

    [Description("Lets a bot step out of a swinging door's way, wait for others to clear it and walk around an open door in its path.")]
    [DataMember, Category("Door interactions"), Name("Step clear of doors")]
    public bool StepClearOfDoors = true;

    [Description("Makes the swung-open door panel an obstacle so bots can plan paths around it.")]
    [DataMember, Category("Door interactions"), Name("Carve open door leaves")]
    public bool CarveOpenDoorLeaves = true;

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
    }
}
