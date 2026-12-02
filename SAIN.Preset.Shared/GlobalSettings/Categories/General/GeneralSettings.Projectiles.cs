using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;

namespace SAIN.Preset.Shared.GlobalSettings.Categories.General;

public partial class GeneralSettings
{
    [DataMember, Category("Combat tactics"), Name("Track own grenades")]
    [Description("Respond to the actual position of a bot's own grenade, including rebounds.")]
    public bool TrackOwnGrenades = true;

    [DataMember, Category("Combat tactics"), Name("Grenade departure grace"), MinMax(0f, 2f)]
    public float OwnGrenadeDepartureGrace = .7f;

    [DataMember, Category("Combat tactics"), Name("Grenade escape padding"), MinMax(1f, 8f)]
    public float OwnGrenadeExitPadding = 4f;

    [DataMember, Category("Combat tactics"), Name("Grenade tracking interval"), MinMax(.05f, .2f)]
    public float OwnGrenadeRefresh = .1f;
}
