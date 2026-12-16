using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;

namespace SAIN.Preset.Shared.GlobalSettings.Categories.General;

public partial class GeneralSettings
{
    [DataMember, Category("Combat tactics"), Name("React to Manimal gas")]
    [Description("Recognize the optional mod's clouds and apply exposure according to protection.")]
    public bool ReactToGas = true;

    [Description("Seconds in the cloud needed to build up to full exposure.")]
    [DataMember, Category("Combat tactics"), Name("Gas exposure build-up (seconds)"), MinMax(1f, 15f)]
    public float GasExposureRamp = 4f;

    [Description("How many seconds it takes gas exposure to wear off once the bot leaves the cloud.")]
    [DataMember, Category("Combat tactics"), Name("Gas exposure recovery (seconds)"), MinMax(1f, 30f)]
    public float GasExposureRecovery = 8f;

    [Description("Seconds between checks for gas at the bot's position.")]
    [DataMember, Category("Combat tactics"), Name("Gas sampling interval (seconds)"), MinMax(.1f, .5f)]
    public float GasSampleInterval = .25f;

    [Description("Minimum seconds between coughs from the same exposed bot.")]
    [DataMember, Category("Combat tactics"), Name("Gas cough interval (seconds)"), MinMax(1f, 15f)]
    public float GasCoughInterval = 3.5f;

    [DataMember, Category("Combat tactics"), Name("Judge offensive grenade throws")]
    [Description("Use the bot's last personal contact and the available trajectory to decide whether to spend a grenade.")]
    public bool JudgeOffensiveGrenades = true;

    [Description("Starting percentage chance to spend a grenade on a possible throw, before situational bonuses.")]
    [DataMember, Category("Combat tactics"), Name("Base chance to spend a grenade"), MinMax(0f, 100f)]
    public float GrenadeJudgmentChance = 50;

    [DataMember, Category("Combat tactics"), Name("Use personal contact when reacting to grenades")]
    [Description("An aggressive bot can push toward a contact it has recently seen or heard itself.")]
    public bool PersonalGrenadeReaction = true;

    [DataMember, Category("Combat tactics"), Name("Spread squadmates escaping a grenade")]
    [Description("Prefer a different escape destination when a nearby squadmate is moving away from the same grenade.")]
    public bool SpreadGrenadeEscapes = true;

    [DataMember, Category("Combat tactics"), Name("Choose a timed grenade for the destination")]
    [Description("Choose between the fragmentation grenades the bot actually carries.")]
    public bool ChooseTimedGrenade = true;

    [Description("Favors a shorter fuse when choosing a grenade for an indoor target.")]
    [DataMember, Category("Combat tactics"), Name("Prefer a short timer indoors")]
    public bool PreferShortGrenadeIndoors = true;

    [Description("Targets within this many metres count as close when choosing a shorter fuse.")]
    [DataMember, Category("Combat tactics"), Name("Short timer distance"), MinMax(5f, 40f)]
    public float ShortGrenadeDistance = 20f;

    [Description("Shortest fuse, in seconds, a bot will accept when selecting a timed grenade.")]
    [DataMember, Category("Combat tactics"), Name("Minimum selectable timer"), MinMax(2.5f, 5f)]
    public float MinimumGrenadeTimer = 2.5f;

    [DataMember, Category("Combat tactics"), Name("Track own grenades")]
    [Description("Respond to the actual position of a bot's own grenade, including rebounds.")]
    public bool TrackOwnGrenades = true;

    [Description("How many seconds the bot allows its thrown grenade to move away before reacting to it as a nearby danger.")]
    [DataMember, Category("Combat tactics"), Name("Grenade departure grace"), MinMax(0f, 2f)]
    public float OwnGrenadeDepartureGrace = .7f;

    [Description("Extra metres to put between the bot and the danger area when escaping its own grenade.")]
    [DataMember, Category("Combat tactics"), Name("Grenade escape padding"), MinMax(1f, 8f)]
    public float OwnGrenadeExitPadding = 4f;

    [Description("Seconds between updates to the position of a grenade the bot just threw.")]
    [DataMember, Category("Combat tactics"), Name("Grenade tracking interval"), MinMax(.05f, .2f)]
    public float OwnGrenadeRefresh = .1f;
}
