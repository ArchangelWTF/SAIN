using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;

namespace SAIN.Preset.Shared.GlobalSettings.Categories.General;

public partial class GeneralSettings
{
    [DataMember, Category("Combat tactics"), Name("Cover a squadmate's throw")]
    [Description("A nearby squadmate can hold its angle while a bot is busy throwing during an encounter with a player.")]
    public bool CoordinateSquadThrow = true;

    [DataMember, Category("Combat tactics"), Name("Watch building exits")]
    [Description(
        "Squads can watch exits after seeing an enemy enter a building, even if an exit is left open. Aggressive leaders wait up to 1 minute, normal leaders 3 and cautious leaders 5. Danger or lost coverage ends the watch early."
    )]
    public bool WatchBuildingExits = true;

    [DataMember, Category("Combat tactics"), Name("Coordinate squad assaults")]
    [Description("Squadmates can advance together when one of them has personally observed an opening.")]
    public bool CoordinateSquadAssault = true;

    [Description("Raise this to require stronger signs of weakness before squadmates advance together.")]
    [DataMember, Category("Combat tactics"), Name("Observed weakness required for a squad assault"), MinMax(.1f, 1f)]
    public float SquadAssaultWeakness = .5f;
}
