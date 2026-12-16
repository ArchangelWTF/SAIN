using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;

namespace SAIN.Preset.Shared.GlobalSettings.Categories.General;

public partial class GeneralSettings
{
    [Description("Checks possible throw paths toward tactical targets such as a blind corner or doorway.")]
    [DataMember, Category("Combat tactics"), Name("Check tactical grenade trajectories")]
    public bool TacticalGrenadeTrajectories = true;

    [Description("Lets bots consider landing a grenade around a blind corner near the enemy's last known position.")]
    [DataMember, Category("Combat tactics"), Name("Consider blind corners for throws")]
    public bool GrenadeCornerTargets = true;

    [Description("Lets bots consider throwing through an open doorway when the enemy may be inside.")]
    [DataMember, Category("Combat tactics"), Name("Consider open doorways for throws")]
    public bool GrenadeDoorTargets = true;

    [Description("Limits how far away, in metres, a bot considers these tactical grenade targets.")]
    [DataMember, Category("Combat tactics"), Name("Tactical throw range"), MinMax(10f, 75f)]
    public float TacticalThrowRange = 45f;

    [Description(
        "Maximum distance in metres between a blind corner and the enemy's last known position for a bot to consider throwing there."
    )]
    [DataMember, Category("Combat tactics"), Name("Blind corner distance"), MinMax(1f, 8f)]
    public float TacticalThrowCornerDistance = 5f;

    [Description("How many seconds a bot can reuse a prepared throw before it must check the trajectory again.")]
    [DataMember, Category("Combat tactics"), Name("Prepared throw lifetime"), MinMax(.1f, .5f)]
    public float PreparedThrowLifetime = .5f;

    [Description("How many metres past the doorway to aim the first candidate throw.")]
    [DataMember, Category("Combat tactics"), Name("First doorway target depth"), MinMax(.8f, 4f)]
    public float DoorThrowDepthFirst = 1.8f;

    [Description("How many metres into the room to place the second possible landing spot.")]
    [DataMember, Category("Combat tactics"), Name("Second doorway target depth"), MinMax(.8f, 4f)]
    public float DoorThrowDepthSecond = 1.2f;

    [Description("How many metres inside the doorway to test for the third possible landing spot.")]
    [DataMember, Category("Combat tactics"), Name("Third doorway target depth"), MinMax(.8f, 4f)]
    public float DoorThrowDepthThird = 2.6f;

    [Description("Lets a bot use a nearby hostile grenade explosion as a clue to who threw it.")]
    [DataMember, Category("Combat tactics"), Name("Identify nearby hostile grenade throwers")]
    public bool HearNearbyThrower = true;

    [Description("How close the explosion must be, in metres, for the listener to consider the hostile thrower a contact.")]
    [DataMember, Category("Combat tactics"), Name("Explosion contact radius (m)"), MinMax(5f, 100f)]
    public float ExplosionContactRange = 25f;

    [Description("Checks which carried grenades are suitable for an attack before the bot picks one.")]
    [DataMember, Category("Combat tactics"), Name("Filter offensive grenades")]
    public bool FilterOffensiveGrenades = true;

    [Description("Lets bots choose a flash grenade when picking a throwable for an attack.")]
    [DataMember, Category("Combat tactics"), Name("Allow offensive flash grenades")]
    public bool AllowOffensiveFlash = true;
}
