using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;

namespace SAIN.Preset.Shared.GlobalSettings.Categories.General;

public partial class GeneralSettings
{
    [DataMember, Category("Combat tactics"), Name("Check tactical grenade trajectories")]
    public bool TacticalGrenadeTrajectories = true;

    [DataMember, Category("Combat tactics"), Name("Consider blind corners for throws")]
    public bool GrenadeCornerTargets = true;

    [DataMember, Category("Combat tactics"), Name("Consider open doorways for throws")]
    public bool GrenadeDoorTargets = true;

    [DataMember, Category("Combat tactics"), Name("Tactical throw range"), MinMax(10f, 75f)]
    public float TacticalThrowRange = 45f;

    [DataMember, Category("Combat tactics"), Name("Blind corner distance"), MinMax(1f, 8f)]
    public float TacticalThrowCornerDistance = 5f;

    [DataMember, Category("Combat tactics"), Name("Prepared throw lifetime"), MinMax(.1f, .5f)]
    public float PreparedThrowLifetime = .5f;

    [DataMember, Category("Combat tactics"), Name("First doorway target depth"), MinMax(.8f, 4f)]
    public float DoorThrowDepthFirst = 1.8f;
    [DataMember, Category("Combat tactics"), Name("Second doorway target depth"), MinMax(.8f, 4f)]
    public float DoorThrowDepthSecond = 1.2f;
    [DataMember, Category("Combat tactics"), Name("Third doorway target depth"), MinMax(.8f, 4f)]
    public float DoorThrowDepthThird = 2.6f;

    [DataMember, Category("Combat tactics"), Name("Identify nearby hostile grenade throwers")]
    public bool HearNearbyThrower = true;

    [DataMember, Category("Combat tactics"), Name("Explosion contact radius (m)"), MinMax(5f, 100f)]
    public float ExplosionContactRange = 25f;

    [DataMember, Category("Combat tactics"), Name("Filter offensive grenades")]
    public bool FilterOffensiveGrenades = true;

    [DataMember, Category("Combat tactics"), Name("Allow offensive flash grenades")]
    public bool AllowOffensiveFlash = true;

}
