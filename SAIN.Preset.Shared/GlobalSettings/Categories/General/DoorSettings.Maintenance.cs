using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;

namespace SAIN.Preset.Shared.GlobalSettings.Categories.General;

public partial class DoorSettings
{
    [DataMember, Category("Door interactions"), Name("Close doors to clear a route")]
    public bool CloseBlockingDoors = false;
    [DataMember, Category("Door interactions"), Name("Squad open grace"), MinMax(1f, 30f)]
    public float DoorOpenGrace = 6f;
    [DataMember, Category("Door interactions"), Name("Occupied doorway radius"), MinMax(.75f, 3f)]
    public float DoorOccupiedRadius = 1.5f;
    [DataMember, Category("Door interactions"), Name("Failed close cooldown"), MinMax(2f,60f)]
    public float DoorCloseRetry = 10f;
    [DataMember, Category("Door interactions"), Name("Recover frozen interactions")]
    public bool RecoverFrozenDoors = true;
    [DataMember, Category("Door interactions"), Name("Door suspicion delay"), MinMax(.75f,5f)]
    public float DoorSuspicionDelay = 1.2f;
    [DataMember, Category("Door interactions"), Name("Door angle stability interval"), MinMax(.25f,2f)]
    public float DoorStableDuration = .5f;
    [DataMember, Category("Door interactions"), Name("Door sample interval"), MinMax(.1f,.5f)]
    public float DoorSampleInterval = .25f;
    [DataMember, Category("Door interactions"), Name("Door animation grace"), MinMax(4f,15f)]
    public float DoorAnimationGrace = 8f;
    [DataMember, Category("Door interactions"), Name("Door uncertainty limit"), MinMax(3f,15f)]
    public float DoorUncertaintyLimit = 5f;
    [DataMember, Category("Door interactions"), Name("Correct reversed door leaves")]
    public bool CorrectDoorMotion = true;
    [DataMember, Category("Door interactions"), Name("Push away from bots")]
    public bool DoorPushAway = true;
    [DataMember, Category("Door interactions"), Name("Carve open door leaves")]
    public bool CarveOpenDoorLeaves = true;
    [DataMember, Category("Door interactions"), Name("Door jam delay"), MinMax(.75f,5f)]
    public float DoorJamDelay = 1.5f;
    [DataMember, Category("Door interactions"), Name("Reversed leaf distance"), MinMax(.5f,2f)]
    public float DoorLeafDistance = 1.2f;
    [DataMember, Category("Door interactions"), Name("Door correction duration"), MinMax(.25f,2f)]
    public float DoorSwingDuration = .5f;
    [DataMember, Category("Door interactions"), Name("Human clearance"), MinMax(1.5f,4f)]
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
