using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;

namespace SAIN.Preset.Shared.GlobalSettings.Categories.General;

public partial class GeneralSettings
{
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
