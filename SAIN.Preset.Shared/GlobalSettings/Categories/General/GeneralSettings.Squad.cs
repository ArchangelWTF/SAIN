using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;

namespace SAIN.Preset.Shared.GlobalSettings.Categories.General;

public partial class GeneralSettings
{
    [DataMember, Category("Combat tactics"), Name("Yield to squadmates who are firing")]
    [Description("Pause before entering an active teammate's firing lane, or move sideways when already in it.")]
    public bool YieldToSquadFire = true;

    [DataMember, Category("Combat tactics"), Name("Hold fire for crossing squadmates")]
    [Description("Check the predicted position of living squadmates before and during a burst.")]
    public bool PredictSquadCrossings = true;

    [DataMember, Category("Combat tactics"), Name("Squad crossing prediction"), MinMax(.1f, .5f)]
    [Description("Seconds ahead to check a moving squadmate.")]
    public float SquadCrossingPrediction = .3f;

    [DataMember, Category("Combat tactics"), Name("Squad crossing radius"), MinMax(.2f, .8f)]
    [Description("Clearance in metres around the predicted body.")]
    public float SquadCrossingRadius = .55f;
}
