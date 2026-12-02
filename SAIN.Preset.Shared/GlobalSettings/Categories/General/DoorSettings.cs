using System;
using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;

namespace SAIN.Preset.Shared.GlobalSettings.Categories.General;

[DataContract]
public partial class DoorSettings : SAINSettingsBase<DoorSettings>, ISAINSettings
{
    [DataMember]
    [Category("Door traversal")]
    [Name("Improve door traversal")]
    [Description("Let eligible PMCs anticipate obstructed doors on their current route.")]
    public bool DoorTransitEnabled = true;

    [DataMember]
    [Category("Door traversal")]
    [Name("Anticipation distance")]
    [Description("How many metres ahead a PMC checks its route for an obstructed door.")]
    [MinMax(1f, 5f)]
    public float DoorTransitAnticipation = 3f;

    [DataMember]
    [Category("Door traversal")]
    [Name("Slow down within")]
    [Description("Distance in metres at which an obstructed door limits movement speed.")]
    [MinMax(0.5f, 3f)]
    public float DoorTransitSlowDistance = 1.5f;

    [DataMember]
    [Category("Door traversal")]
    [Name("Movement speed cap")]
    [Description("Maximum normalized movement speed while approaching an obstructed door.")]
    [MinMax(0.1f, 0.7f)]
    public float DoorTransitSpeedCap = 0.25f;

    [DataMember]
    [Category("Door traversal")]
    [Name("Reconsider after blockage")]
    [Description("Time in seconds before a PMC reconsiders a continuously obstructed route.")]
    [MinMax(2f, 8f)]
    public float DoorTransitBlockedLimit = 4f;

    [DataMember]
    [Category("Door traversal")]
    [Name("Wait for native door entry")]
    [Description("When the game starts a door entry animation, let it finish before moving again.")]
    public bool NativeDoorEntry = true;

    [DataMember]
    [Category("Door traversal")]
    [Name("Check live door panels")]
    [Description("Check the current position of door panels when choosing a tactical stopping point.")]
    public bool CheckLiveDoorPanels = true;

    [DataMember]
    [Category("Door traversal")]
    [Name("Door panel clearance")]
    [Description("Minimum distance in metres between a tactical stopping point and a door panel.")]
    [MinMax(.25f, 1.25f)]
    public float DoorPanelClearance = .55f;

    [OnDeserialized]
    private void OnDeserialized(StreamingContext context) => Update();

    public override void Update()
    {
        ValidateMaintenance();
        DoorPanelClearance = Bounded(DoorPanelClearance, .25f, 1.25f, .55f);
        DoorTransitAnticipation = Bounded(DoorTransitAnticipation, 1f, 5f, 3f);
        DoorTransitSlowDistance = Bounded(DoorTransitSlowDistance, 0.5f, Math.Min(3f, DoorTransitAnticipation), 1.5f);
        DoorTransitSpeedCap = Bounded(DoorTransitSpeedCap, 0.1f, 0.7f, 0.25f);
        DoorTransitBlockedLimit = Bounded(DoorTransitBlockedLimit, 2f, 8f, 4f);
    }

    private static float Bounded(float value, float minimum, float maximum, float fallback) =>
        Math.Clamp(float.IsNaN(value) || float.IsInfinity(value) ? fallback : value, minimum, maximum);

    //[Name("SAIN Door Handling")]
    //[Description("WIP")]
    //public bool NewDoorOpening = true;

    [DataMember]
    [Name("No Door Animations")]
    [Description(
        "Bots auto open doors instead of getting stuck in an animation, if fika is loaded, this is ignored and it is always disabled."
    )]
    public bool NoDoorAnimations = true;

    [DataMember]
    [Name("Always Push Open Doors")]
    [Description(
        "Only applies if No Door Animations is set to on. Bots will always push open doors to avoid getting stuck. Can cause cursed looking doors sometimes, but greatly improves their ability to navigate."
    )]
    public bool InvertDoors = true;

    [DataMember]
    [Name("Disable All Doors")]
    [Description("Doors are hard, just turn them all off. Only targets doors that can be open/closed normally.")]
    public bool DisableAllDoors = false;
}
