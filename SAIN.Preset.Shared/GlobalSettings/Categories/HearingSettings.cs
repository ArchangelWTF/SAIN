using System.Collections.Generic;
using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;
using SAIN.Preset.Shared.Enums;

namespace SAIN.Preset.Shared.GlobalSettings.Categories;

[DataContract]
public struct HearingDelaySettings(
    float PeaceDelay,
    float ActiveEnemyDelay,
    float OtherEnemyDelay,
    float UnknownEnemyDelay,
    float InRandomizationMin = 1f,
    float InRandomizationMax = 1f
)
{
    public HearingDelaySettings()
        : this(.2f, .2f, .2f, .2f) { }

    [DataMember, Name("Out of combat (s)"), MinMax(0f, 1f, 100f)]
    [Description("Seconds before a bot without an active enemy reacts to a sound, after the sound reaches it.")]
    public float AtPeace = PeaceDelay;

    [DataMember, Name("Current enemy (s)"), MinMax(0f, 1f, 100f)]
    [Description("How long the bot waits to react to its current opponent.")]
    public float ActiveEnemy = ActiveEnemyDelay;

    [DataMember, Name("Other known enemy (s)"), MinMax(0f, 1f, 100f)]
    [Description("Delay for a different opponent the bot already knew about.")]
    public float OtherEnemy_Known = OtherEnemyDelay;

    [DataMember, Name("New enemy (s)"), MinMax(0f, 1f, 100f)]
    [Description("Delay when another opponent makes a sound before the bot knows about them.")]
    public float OtherEnemy_Unknown = UnknownEnemyDelay;

    [DataMember, Name("Minimum delay multiplier"), MinMax(0f, 3f, 100f)]
    [Description("Lower end of the random factor applied to the reaction delay. Set both multipliers to 1 for a fixed delay.")]
    public float RandomizationMin = InRandomizationMin;

    [DataMember, Name("Maximum delay multiplier"), MinMax(0f, 3f, 100f)]
    [Description("Upper end of the random factor. At 1.5 a bot can take up to 50% longer to react.")]
    public float RandomizationMax = InRandomizationMax;
}

[DataContract]
public class HearingSettings : SAINSettingsBase<HearingSettings>, ISAINSettings
{
    [DataMember, Name("AI movement sounds")]
    public MovementHearingSettings MovementSounds = new();

    [DataMember, Name("Hearing between floors")]
    public FloorHearingSettings FloorHearing = new();

    [Description("Lets bots notice distant shots and look toward them or investigate them.")]
    [DataMember, Category("Distant gunfire"), Name("React to distant gunfire")]
    public bool TacticalGunfire = true;

    [Description("Lets distant shots prompt a bot to investigate their source.")]
    [DataMember, Category("Distant gunfire"), Name("Allow distant searches")]
    public bool AllowDistantGunfireSearch = true;

    [Description("Farthest distance in metres at which distant gunfire can draw the bot's attention.")]
    [DataMember, Category("Distant gunfire"), Name("Maximum interest distance (m)"), MinMax(10f, 500f)]
    public float GunfireInterestDistance = 250f;

    [Description("Minimum seconds between glances toward distant gunfire.")]
    [DataMember, Category("Distant gunfire"), Name("Minimum interval between glances (s)"), MinMax(3f, 60f)]
    public float GunfireLookInterval = 8f;

    [Description("Minimum seconds between searches triggered by distant gunfire.")]
    [DataMember, Category("Distant gunfire"), Name("Minimum interval between searches (s)"), MinMax(15f, 300f)]
    public float GunfireSearchInterval = 60f;

    [Description("Seconds the bot remembers that gunfire was directed at it.")]
    [DataMember, Category("Distant gunfire"), Name("Incoming fire memory (s)"), MinMax(1f, 15f)]
    public float IncomingGunfireMemory = 5f;

    static HearingSettings()
    {
        // Hearing Dispersion
        HEAR_DISPERSION_VALUES_Defaults = new Dictionary<SAINSoundType, float>()
        {
            { SAINSoundType.Shot, 17.5f },
            { SAINSoundType.SuppressedShot, 13.5f },
            { SAINSoundType.FootStep, 12.5f },
        };
        const float defaultDispersion = 12.5f;
        Helpers.ListHelpers.PopulateKeys(HEAR_DISPERSION_VALUES_Defaults, defaultDispersion);

        // Gunfire Hearing Distances
        HearingDistancesDefaults = new Dictionary<string, float>()
        {
            { Calibers.Caliber20x1mm, 50 },
            { Calibers.Caliber9x18PM, 110f },
            { Calibers.Caliber9x19PARA, 110f },
            { Calibers.Caliber46x30, 120f },
            { Calibers.Caliber9x21, 120f },
            { Calibers.Caliber57x28, 120f },
            { Calibers.Caliber762x25TT, 120f },
            { Calibers.Caliber1143x23ACP, 115f },
            { Calibers.Caliber9x33R, 125 },
            { Calibers.Caliber545x39, 160 },
            { Calibers.Caliber556x45NATO, 160 },
            { Calibers.Caliber9x39, 160 },
            { Calibers.Caliber762x35, 175 },
            { Calibers.Caliber762x39, 175 },
            { Calibers.Caliber366TKM, 175 },
            { Calibers.Caliber762x51, 200f },
            { Calibers.Caliber127x55, 200f },
            { Calibers.Caliber762x54R, 225f },
            { Calibers.Caliber86x70, 250f },
            { Calibers.Caliber20g, 185 },
            { Calibers.Caliber12g, 185 },
            { Calibers.Caliber23x75, 210 },
            { Calibers.Caliber26x75, 50 },
            { Calibers.Caliber30x29, 50 },
            { Calibers.Caliber40x46, 50 },
            { Calibers.Caliber40mmRU, 50 },
            { Calibers.Caliber127x99, 275 },
            { Calibers.Caliber127x108, 300 },
            { Calibers.Caliber725, 400 },
            { Calibers.Caliber68x51, 200f },
            { Calibers.Default, 125 },
        };
        const float defaultDistance = 125;
        Helpers.ListHelpers.PopulateKeys(HearingDistancesDefaults, Calibers.All, defaultDistance);
    }

    [DataMember]
    [Name("Door Open Sound Range")]
    [Description("The Maximum range a bot can hear a door opening")]
    [Category("Hearing Distance")]
    [MinMax(0, 100, 1)]
    public float DOOR_OPEN_SOUND_RANGE = 40;

    [DataMember]
    [Name("Door Kick Sound Range")]
    [Description("The Maximum range a bot can hear a door being kicked")]
    [Category("Hearing Distance")]
    [MinMax(0, 100, 1)]
    public float DOOR_KICK_SOUND_RANGE = 65;

    [DataMember]
    [Name("Jump Sound Range")]
    [Description("The Maximum range a bot can hear someone jumping")]
    [Category("Hearing Distance")]
    [MinMax(0, 100, 1)]
    [Hidden]
    public float JUMP_SOUND_RANGE = 65;

    [DataMember]
    [MinMax(0.1f, 1f, 100f)]
    [Advanced]
    [Hidden]
    public float JUMP_SOUND_INTERVAL = 0.5f;

    [DataMember]
    [Name("Rain Sound Multiplier - Outdoors")]
    [Description(
        "If it is raining, reduce heard distances by up to X amount. Depending on intensity of rain. Scales linearly with rain value."
    )]
    [Category("Hearing Distance")]
    [MinMax(0.01f, 1f, 1000f)]
    public float RAIN_SOUND_COEF_OUTSIDE = 0.5f;

    [DataMember]
    [Name("Rain Sound Multiplier - Inside Building")]
    [Description(
        "If it is raining, reduce heard distances by up to X amount. Depending on intensity of rain. Scales linearly with rain value."
    )]
    [Category("Hearing Distance")]
    [MinMax(0.01f, 1f, 1000f)]
    public float RAIN_SOUND_COEF_INSIDE = 0.75f;

    [DataMember]
    [Name("Max Footstep Audio Distance")]
    [Description(
        "The Maximum Range that a bot can hear footsteps, sprinting, and jumping, turning, gear sounds, and any movement related sounds, in meters. "
            + "This is a theoretical max range, actual range heavily changes depending on conditions."
    )]
    [Category("Hearing Distance")]
    [MinMax(10f, 150f, 100f)]
    public float MaxFootstepAudioDistance = 70f;

    [DataMember]
    [Name("Max Footstep Audio Distance without Headphones")]
    [Description(
        "The Maximum Range that a bot can hear footsteps, sprinting, and jumping, turning, gear sounds, and any movement related sounds, in meters. "
            + "This is a theoretical max range, actual range heavily changes depending on conditions."
    )]
    [Category("Hearing Distance")]
    [MinMax(10f, 150f, 100f)]
    public float MaxFootstepAudioDistanceNoHeadphones = 50f;

    [DataMember]
    [Name("Hearing Randomization and Estimation")]
    [Description(Dispersion_descr)]
    [Category("Position Randomization")]
    [Advanced]
    [MinMax(1f, 100f, 1000f)]
    [DefaultDictionary(nameof(HEAR_DISPERSION_VALUES_Defaults))]
    public Dictionary<SAINSoundType, float> HEAR_DISPERSION_VALUES = new()
    {
        { SAINSoundType.Shot, 17.5f },
        { SAINSoundType.SuppressedShot, 13.5f },
        { SAINSoundType.FootStep, 12.5f },
    };

    [IgnoreDataMember]
    [Hidden]
    public static readonly Dictionary<SAINSoundType, float> HEAR_DISPERSION_VALUES_Defaults;

    [DataMember]
    [Name("Unheard Shot Bullet Fly-by Modifier")]
    [Description(
        "When a bot has a bullet fly by them, the dispersion on the source of the gunshot will be X times more random, "
            + "so a value of 2 will mean that it will multiply the randomized position to be 2x as far as originally calculated."
    )]
    [Category("Position Randomization")]
    [Advanced]
    [MinMax(1f, 10f, 100f)]
    public float HEAR_DISPERSION_BULLET_FELT_MOD = 1f;

    [DataMember]
    [Name("Minimum Hearing Randomization")]
    [Description("Minimum radius in metres used to estimate a sound source. A nearby last known position still takes priority.")]
    [Category("Position Randomization")]
    [Advanced]
    [MinMax(0.0f, 2f, 1000f)]
    public float HEAR_DISPERSION_MIN = 0f;

    [DataMember]
    [Name("No Randomization Distance")]
    [Description(
        "If the distance to a sound is less and or equal to this number, a bot will perfectly predict the source position, so no randomization or dispersion at all. "
            + "A value of 0 will disable this."
    )]
    [Category("Position Randomization")]
    [Advanced]
    [MinMax(0f, 50f, 1000f)]
    [Hidden]
    public float HEAR_DISPERSION_MIN_DISTANCE_THRESH = 10f;

    [DataMember]
    [Name("Max Randomization Distance")]
    [Description("The max cap, in meters, that an estimated position can be from the real position that a sound is played from. ")]
    [Category("Position Randomization")]
    [Advanced]
    [MinMax(10f, 250f, 1000f)]
    public float HEAR_DISPERSION_MAX_DISPERSION = 50f;

    [DataMember]
    [Name("Hearing Randomization Angle - Maximum")]
    [Description(Hear_angle_descr)]
    [Category("Position Randomization")]
    [Advanced]
    [MinMax(0.1f, 3f, 1000f)]
    public float HEAR_DISPERSION_ANGLE_MULTI_MAX = 1.5f;

    [DataMember]
    [Name("Hearing Randomization Angle - Minimum")]
    [Description(Hear_angle_descr)]
    [Category("Position Randomization")]
    [Advanced]
    [MinMax(0.1f, 3f, 1000f)]
    public float HEAR_DISPERSION_ANGLE_MULTI_MIN = 0.5f;

    [DataMember]
    [Name("Bunker Audio Range")]
    [Description("Reduces audio range if a bot and an enemy are not in the same bunker")]
    [Category("Hearing Environment Modifiers")]
    [Advanced]
    [MinMax(0.01f, 1f, 1000f)]
    public float BUNKER_REDUCTION_COEF = 0.2f;

    [DataMember]
    [Name("Bunker Elevation Range")]
    [Description("Reduces audio range if a bot and an enemy are both in a bunker, but at different levels")]
    [Category("Hearing Environment Modifiers")]
    [Advanced]
    [MinMax(0.01f, 1f, 100f)]
    public float BUNKER_ELEV_DIFF_COEF = 0.66f;

    [DataMember]
    [Name("Gunshot Occlusion")]
    [Description("If an obstacle is inbetween a bot's head and the position of a sound, reduce its range by this amount")]
    [Category("Hearing Environment Modifiers")]
    [Advanced]
    [MinMax(0.01f, 1f, 1000f)]
    public float GUNSHOT_OCCLUSION_MOD = 0.8f;

    [DataMember]
    [Name("Suppressed Gunshot Occlusion")]
    [Description("If an obstacle is inbetween a bot's head and the position of a sound, reduce its range by this amount")]
    [Category("Hearing Environment Modifiers")]
    [Advanced]
    [MinMax(0.01f, 1f, 100f)]
    public float GUNSHOT_OCCLUSION_MOD_SUPP = 0.65f;

    [DataMember]
    [Name("Footstep Occlusion")]
    [Description("If an obstacle is inbetween a bot's head and the position of a sound, reduce its range by this amount")]
    [Category("Hearing Environment Modifiers")]
    [Advanced]
    [MinMax(0.01f, 1f, 1000f)]
    public float FOOTSTEP_OCCLUSION_MOD = 0.6f;

    [DataMember]
    [Name("Sprint Occlusion")]
    [Description("If an obstacle is inbetween a bot's head and the position of a sound, reduce its range by this amount")]
    [Category("Hearing Environment Modifiers")]
    [Advanced]
    [MinMax(0.01f, 1f, 100f)]
    public float FOOTSTEP_OCCLUSION_MOD_SPRINT = 0.8f;

    [DataMember]
    [Name("Other Occlusion")]
    [Description("If an obstacle is inbetween a bot's head and the position of a sound, reduce its range by this amount")]
    [Category("Hearing Environment Modifiers")]
    [Advanced]
    [MinMax(0.01f, 1f, 100f)]
    public float OTHER_OCCLUSION_MOD = 0.6f;

    [DataMember]
    [Name("Indoor / Outdoor Difference - Gunfire")]
    [Description("If bots are not in the same area as the source of a sound, reduce audio range by this amount")]
    [Category("Hearing Environment Modifiers")]
    [Advanced]
    [MinMax(0.01f, 1f, 1000f)]
    public float GUNSHOT_ENVIR_MOD = 0.65f;

    [DataMember]
    [Name("Indoor / Outdoor Difference - Footsteps/Other")]
    [Description("If bots are not in the same area as the source of a sound, reduce audio range by this amount")]
    [Category("Hearing Environment Modifiers")]
    [Advanced]
    [MinMax(0.01f, 1f, 100f)]
    public float FOOTSTEP_ENVIR_MOD = 0.7f;

    [DataMember]
    [Name("Environment Modifier Minimum")]
    [Description("")]
    [Category("Hearing Environment Modifiers")]
    [DeveloperOption]
    [MinMax(0.01f, 1f, 1000f)]
    public float MIN_ENVIRONMENT_MOD = 0.05f;

    [DataMember]
    [Name("No Headphones")]
    [Description("If a bot does not have headphones, reduce audible range of all sounds by this amount.")]
    [Category("Hearing Modifiers")]
    [MinMax(0.01f, 1f, 1000f)]
    public float HEAR_MODIFIER_NO_EARS = 0.6f;

    [DataMember]
    [Name("Heavy Helmet")]
    [Description("If a bot is wearing a heavy helmet, reduce audible range of all sounds by this amount.")]
    [Category("Hearing Modifiers")]
    [MinMax(0.01f, 1f, 100f)]
    public float HEAR_MODIFIER_HEAVY_HELMET = 0.8f;

    [DataMember]
    [Name("Dying")]
    [Description("If a bot is dying or seriously injured, reduce audible range of all sounds by this amount.")]
    [Category("Hearing Modifiers")]
    [MinMax(0.01f, 1f, 1000f)]
    public float HEAR_MODIFIER_DYING = 0.8f;

    [DataMember]
    [Name("Sprinting")]
    [Description("If a bot is sprinting, reduce audible range of all sounds by this amount.")]
    [Category("Hearing Modifiers")]
    [Advanced]
    [MinMax(0.01f, 1f, 1000f)]
    public float HEAR_MODIFIER_SPRINT = 0.85f;

    [DataMember]
    [Name("Heavy Breathing")]
    [Description("If a bot is breathing heavily, reduce audible range of all sounds by this amount.")]
    [Category("Hearing Modifiers")]
    [Advanced]
    [MinMax(0.01f, 1f, 1000f)]
    public float HEAR_MODIFIER_HEAVYBREATH = 0.65f;

    [DataMember]
    [Name("Minimum Hear Modifier")]
    [Description("Final Multiplier will not go below this value.")]
    [Category("Hearing Modifiers")]
    [DeveloperOption]
    [MinMax(0.01f, 1f, 1000f)]
    public float HEAR_MODIFIER_MIN_CLAMP = 0.01f;

    [DataMember]
    [Name("Maximum Hear Modifier")]
    [Description("Final Multiplier will not go above this value.")]
    [Category("Hearing Modifiers")]
    [DeveloperOption]
    [MinMax(1f, 5f, 1000f)]
    public float HEAR_MODIFIER_MAX_CLAMP = 5f;

    [DataMember]
    [Name("Minimum Hearing Modifier Distance")]
    [Description("Sounds that originate closer than this have a 100% chance of being heard.")]
    [Category("Hearing Modifiers")]
    [Advanced]
    [MinMax(0f, 50f, 100f)]
    [Hidden]
    public float HEAR_MODIFIER_MAX_AFFECT_DIST = 3f;

    [DataMember]
    [Name("Scale Start Distance - No Headphones")]
    [Description("Sounds that originate closer than this have a 100% chance of being heard.")]
    [Category("Hearing Chance")]
    [Advanced]
    [MinMax(0, 10, 100)]
    public float HEAR_CHANCE_MIN_DIST = 0.25f;

    [DataMember]
    [Name("Scale Start Distance - Headphones")]
    [Description("Sounds that originate closer than this have a 100% chance of being heard.")]
    [Category("Hearing Chance")]
    [Advanced]
    [MinMax(0, 100, 100)]
    public float HEAR_CHANCE_MIN_DIST_HEADPHONES = 1;

    [DataMember]
    [Name("Midrange Coefficient")]
    [Description(
        "If the distance between a sound and the bot is X distance of its max range, increase its chance to hear slightly. So if a sound has a range of 50 meters, and the distance to a bot hears is 25 meters away, that would result in 25 / 50, so 0.5, which is below this mid range value."
    )]
    [Category("Hearing Chance")]
    [Advanced]
    [MinMax(0.00f, 1f, 1000f)]
    public float HEAR_CHANCE_MIDRANGE_COEF = 0.66f;

    [DataMember]
    [Name("Mid range Minimum Chance - Headphones")]
    [Description("If a sound is within mid-range. Increase the minimum chance by this amount")]
    [Category("Hearing Chance")]
    [Advanced]
    [MinMax(0, 100, 1)]
    public float HEAR_CHANCE_MIDRANGE_MINCHANCE_HEADPHONES = 3;

    [DataMember]
    [Name("Long range Minimum Chance - Headphones")]
    [Description("If a sound is further than mid-range. Increase the minimum chance by this amount")]
    [Category("Hearing Chance")]
    [Advanced]
    [MinMax(0, 100, 1)]
    public float HEAR_CHANCE_LONGRANGE_MINCHANCE_HEADPHONES = 1;

    [DataMember]
    [Name("Standing Still Velocity")]
    [Description("Boost Hearing chance slightly if a bot's velocity is under this value.")]
    [Category("Hearing Chance")]
    [Advanced]
    [MinMax(0.0f, 1f, 1000f)]
    public float HEAR_CHANCE_NOTMOVING_VELOCITY = 0.05f;

    [DataMember]
    [Name("Standing Still Min Chance - No Headphones")]
    [Description("If a bot is standing still, add X percent to a bot minimum hear chance for sounds that aren't gunshots.")]
    [Category("Hearing Chance")]
    [Advanced]
    [MinMax(0, 100, 1)]
    public float HEAR_CHANCE_NOTMOVING_MINCHANCE = 2;

    [DataMember]
    [Name("Standing Still Min Chance - Headphones")]
    [Description("If a bot is standing still, add X percent to a bot minimum hear chance for sounds that aren't gunshots.")]
    [Category("Hearing Chance")]
    [MinMax(0, 100, 1)]
    public float HEAR_CHANCE_NOTMOVING_MINCHANCE_HEADPHONES = 4;

    [DataMember]
    [Name("Other Sounds Min Chance - Headphones")]
    [Description("If the type of sound is not footsteps or gunfire, add X percent to a bot minimum hear chance.")]
    [Category("Hearing Chance")]
    [Advanced]
    [MinMax(0, 100, 1)]
    public float HEAR_CHANCE_HEADPHONES_OTHERSOUNDS = 3;

    [DataMember]
    [Name("Active Enemy Min Chance - No Headphones")]
    [Description(
        "If the source of a sound is from a bot's active primary enemy, add X percent to a bot minimum hear chance for sounds that aren't gunshots."
    )]
    [Category("Hearing Chance")]
    [Advanced]
    [MinMax(0, 100, 1)]
    public float HEAR_CHANCE_CURRENTENEMY_MINCHANCE = 2;

    [DataMember]
    [Name("Active Enemy Min Chance - Headphones")]
    [Description(
        "If the source of a sound is from a bot's active primary enemy, add X percent to a bot minimum hear chance for sounds that aren't gunshots."
    )]
    [Category("Hearing Chance")]
    [Advanced]
    [MinMax(0, 100, 1)]
    public float HEAR_CHANCE_CURRENTENEMY_MINCHANCE_HEADPHONES = 3;

    [DataMember]
    [MinMax(1f, 150f, 100f)]
    [Category("Hearing Distance")]
    [Name("Looting Sound")]
    [Advanced]
    public float BaseSoundRange_Looting = 40f;

    [DataMember]
    [MinMax(1f, 150f, 100f)]
    [Category("Hearing Distance")]
    [Name("Footstep Skid and Turn")]
    [Advanced]
    [Hidden]
    public float BaseSoundRange_MovementTurnSkid = 30f;

    [DataMember]
    [MinMax(1f, 150f, 100f)]
    [Category("Hearing Distance")]
    [Name("Grenade Pullout and Pin Pull")]
    [Advanced]
    public float BaseSoundRange_GrenadePinDraw = 35f;

    [DataMember]
    [MinMax(1f, 150f, 100f)]
    [Category("Hearing Distance")]
    [Name("Footstep Sound")]
    [Advanced]
    public float BaseSoundRange_Footstep = 70f;

    [DataMember]
    [MinMax(1f, 150f, 100f)]
    [Category("Hearing Distance")]
    [Name("Sprint Sound")]
    [Advanced]
    public float BaseSoundRange_Sprint = 70f;

    [DataMember]
    [MinMax(1f, 150f, 100f)]
    [Category("Hearing Distance")]
    [Name("Jump Sound")]
    [Advanced]
    public float BaseSoundRange_Jump = 70f;

    [DataMember]
    [MinMax(1f, 150f, 100f)]
    [Category("Hearing Distance")]
    [Name("Prone Sound")]
    [Advanced]
    public float BaseSoundRange_Prone = 50f;

    [DataMember]
    [MinMax(1f, 150f, 100f)]
    [Category("Hearing Distance")]
    [Name("Healing Sound")]
    [Advanced]
    public float BaseSoundRange_Healing = 40f;

    [DataMember]
    [MinMax(1f, 150f, 100f)]
    [Category("Hearing Distance")]
    [Name("Reload Sound")]
    [Advanced]
    public float BaseSoundRange_Reload = 30f;

    [DataMember]
    [MinMax(1f, 150f, 100f)]
    [Category("Hearing Distance")]
    [Name("Surgery Sound")]
    [Advanced]
    public float BaseSoundRange_Surgery = 55f;

    [DataMember]
    [MinMax(1f, 150f, 100f)]
    [Category("Hearing Distance")]
    [Name("Dryfire Sound")]
    [Advanced]
    public float BaseSoundRange_DryFire = 10f;

    [DataMember]
    [MinMax(1f, 150f, 100f)]
    [Category("Hearing Distance")]
    [Name("Fall Landing Sound")]
    [Advanced]
    public float MaxSoundRange_FallLanding = 70;

    [DataMember]
    [MinMax(1f, 150f, 100f)]
    [Category("Hearing Distance")]
    [Name("Aim Down Sights Sound")]
    [Advanced]
    public float BaseSoundRange_AimingandGearRattle = 35f;

    [DataMember]
    [MinMax(1f, 150f, 100f)]
    [Category("Hearing Distance")]
    [Name("Eat and Drink Sound")]
    [Advanced]
    public float BaseSoundRange_EatDrink = 40f;

    [DataMember]
    [MinMax(1f, 150f, 100f)]
    [Category("Hearing Distance")]
    [Name("Max Squad Communication Range - No Headphones")]
    public float MaxRangeToReportEnemyActionNoHeadset = 50f;

    [DataMember, Name("Default reaction delays"), Category("Hearing delay")]
    public HearingDelaySettings BaseHearingDelaySettings = new();

    [DataMember, Name("Reaction delays by sound"), Category("Hearing delay"), Advanced]
    [Description("Each listed sound uses its own delays. Remove an entry to use the default reaction delays again.")]
    public Dictionary<SAINSoundType, HearingDelaySettings> HEARINGDELAY_SETTINGS = new();

    public HearingDelaySettings GetDelaySettings(SAINSoundType soundType)
    {
        return HEARINGDELAY_SETTINGS != null && HEARINGDELAY_SETTINGS.TryGetValue(soundType, out var settings)
            ? settings
            : BaseHearingDelaySettings;
    }

    [DataMember]
    [Name("Global Gunshot Audible Range Multiplier")]
    [MinMax(0.1f, 2f, 100f)]
    [Category("Hearing Distance")]
    public float GunshotAudioMultiplier = 1f;

    [DataMember]
    [Name("Global Footstep Audible Range Multiplier")]
    [MinMax(0.1f, 2f, 100f)]
    [Category("Hearing Distance")]
    public float FootstepAudioMultiplier = 1f;

    [DataMember]
    [Name("Suppressed Sound Modifier")]
    [Description("Audible Gun Range is multiplied by this number when using a suppressor")]
    [MinMax(0.1f, 0.95f, 100f)]
    [Category("Hearing Distance")]
    public float SuppressorModifier = 0.6f;

    [DataMember]
    [Name("Subsonic Sound Modifier")]
    [Description("Audible Gun Range is multiplied by this number when using a suppressor and subsonic ammo")]
    [MinMax(0.1f, 0.95f, 100f)]
    [Category("Hearing Distance")]
    public float SubsonicModifier = 0.33f;

    [DataMember]
    [Name("Hearing Distances by Ammo Type")]
    [Description("How far a bot can hear a gunshot when fired from each specific caliber listed here.")]
    [Category("Hearing Distance")]
    [MinMax(30f, 400f, 10f)]
    [Advanced]
    [DefaultDictionary(nameof(HearingDistancesDefaults))]
    public Dictionary<string, float> HearingDistances = new()
    {
        { Calibers.Caliber9x18PM, 110f },
        { Calibers.Caliber9x19PARA, 110f },
        { Calibers.Caliber46x30, 120f },
        { Calibers.Caliber9x21, 120f },
        { Calibers.Caliber57x28, 120f },
        { Calibers.Caliber762x25TT, 120f },
        { Calibers.Caliber1143x23ACP, 115f },
        { Calibers.Caliber9x33R, 125 },
        { Calibers.Caliber545x39, 160 },
        { Calibers.Caliber556x45NATO, 160 },
        { Calibers.Caliber9x39, 160 },
        { Calibers.Caliber762x35, 175 },
        { Calibers.Caliber762x39, 175 },
        { Calibers.Caliber366TKM, 175 },
        { Calibers.Caliber762x51, 200f },
        { Calibers.Caliber127x55, 200f },
        { Calibers.Caliber762x54R, 225f },
        { Calibers.Caliber86x70, 250f },
        { Calibers.Caliber20g, 185 },
        { Calibers.Caliber12g, 185 },
        { Calibers.Caliber23x75, 210 },
        { Calibers.Caliber20x1mm, 50 },
        { Calibers.Caliber26x75, 50 },
        { Calibers.Caliber30x29, 50 },
        { Calibers.Caliber40x46, 50 },
        { Calibers.Caliber40mmRU, 50 },
        { Calibers.Caliber127x99, 275 },
        { Calibers.Caliber127x108, 300 },
        { Calibers.Caliber725, 400 },
        { Calibers.Caliber68x51, 200f },
        { Calibers.Default, 125 },
    };

    [IgnoreDataMember]
    [Hidden]
    public static readonly Dictionary<string, float> HearingDistancesDefaults = new()
    {
        { Calibers.Caliber9x18PM, 110f },
        { Calibers.Caliber9x19PARA, 110f },
        { Calibers.Caliber46x30, 120f },
        { Calibers.Caliber9x21, 120f },
        { Calibers.Caliber57x28, 120f },
        { Calibers.Caliber762x25TT, 120f },
        { Calibers.Caliber1143x23ACP, 115f },
        { Calibers.Caliber9x33R, 125 },
        { Calibers.Caliber545x39, 160 },
        { Calibers.Caliber556x45NATO, 160 },
        { Calibers.Caliber9x39, 160 },
        { Calibers.Caliber762x35, 175 },
        { Calibers.Caliber762x39, 175 },
        { Calibers.Caliber366TKM, 175 },
        { Calibers.Caliber762x51, 200f },
        { Calibers.Caliber127x55, 200f },
        { Calibers.Caliber762x54R, 225f },
        { Calibers.Caliber86x70, 250f },
        { Calibers.Caliber20g, 185 },
        { Calibers.Caliber12g, 185 },
        { Calibers.Caliber23x75, 210 },
        { Calibers.Caliber20x1mm, 50 },
        { Calibers.Caliber26x75, 50 },
        { Calibers.Caliber30x29, 50 },
        { Calibers.Caliber40x46, 50 },
        { Calibers.Caliber40mmRU, 50 },
        { Calibers.Caliber127x99, 275 },
        { Calibers.Caliber127x108, 300 },
        { Calibers.Caliber725, 400 },
        { Calibers.Caliber68x51, 200f },
        { Calibers.Default, 125 },
    };

    public override void Init(List<ISAINSettings> list)
    {
        Helpers.ListHelpers.CloneEntries(HEAR_DISPERSION_VALUES_Defaults, HEAR_DISPERSION_VALUES);
        Helpers.ListHelpers.CloneEntries(HearingDistancesDefaults, HearingDistances);
        list.Add(this);
        list.Add(FloorHearing ??= new());
        list.Add(MovementSounds ??= new());
    }

    [IgnoreDataMember]
    [Hidden]
    private const string Dispersion_descr =
        "Higher = Less Randomization and more accuracy. "
        + "The distance to the sound's position, in meters, is divided by the number here. "
        + "Example: A unsuppressed gunshot is 150 meters away. And the dispersion value for unsuppressed gunfire is 20. So We divide 150 by 20 to result in 7.5, "
        + "so the randomized position that a bot thinks a gunshot came from is a position within 7.5 meters from the actual source of the gunshot. "
        + "Note: this randomized position must be somewhere that is walkable so that they can potentially be able the investigate it. "
        + "It is also not randomized in height to avoid bots having difficulty navigating to where they think a sound came from, "
        + "so imagine a flat plane around you that extends 7.5 meters away that includes all walkable space, "
        + "if you shoot - that bot 150 away will estimate you are somewhere within that 7.5 meter radius, on the same height level that you are on. "
        + "If there is no walkable space around you, it will find the closest walkable place.";

    [IgnoreDataMember]
    [Hidden]
    private const string Hear_angle_descr =
        "If a bot is looking at the source of a sound, they will be more accurate in their position prediction, up to the Minimum value here. "
        + "If it is directly behind them, randomization will be multiplied by the Maximumm value here. "
        + "It is a linear scale between these, so a sound directly to their right or left, will have the difference between the Maximumm and Minimum. "
        + "Setting both the Min and the Max to 1.0 will disable this system.";
}
