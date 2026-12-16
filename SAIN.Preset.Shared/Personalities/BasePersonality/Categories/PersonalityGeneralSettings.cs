using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;
using SAIN.Preset.Shared.GlobalSettings;
using SAIN.Preset.Shared.Models.Preset.Personalities;

namespace SAIN.Preset.Shared.Personalities.BasePersonality.Categories;

[DataContract]
public class PersonalityGeneralSettings : SAINSettingsBase<PersonalityGeneralSettings>, ISAINSettings
{
    [DataMember]
    [Name("Aggression Multiplier")]
    [Description("Linearly increases or decreases search time and hold ground time.")]
    [MinMax(0.01f, 5f, 100)]
    [Hidden]
    public float AggressionMultiplier = 1f;

    [DataMember]
    [Name("Contact tactic aggression")]
    [Description(
        "Adjusts how aggressively this personality ranks its actions against visible and hidden enemies. A value of -1 uses the personality's default."
    )]
    [MinMax(-1f, 1f, 100)]
    public float ContactTacticAggression = -1f;

    public double GetContactTacticAggression(EPersonality personality)
    {
        if (ContactTacticAggression >= 0f && ContactTacticAggression <= 1f)
        {
            return ContactTacticAggression;
        }

        return personality switch
        {
            EPersonality.Wreckless or EPersonality.GigaChad => 1,
            EPersonality.Chad => .8,
            EPersonality.Rat => .2,
            EPersonality.SnappingTurtle => .3,
            EPersonality.Coward => 0,
            EPersonality.Timmy => .4,
            _ => .5,
        };
    }

    [DataMember]
    [Name("Kick Open All Possible Doors")]
    [Description("If this personality has an enemy, always kick open doors if they can.")]
    public bool KickOpenAllDoors = false;

    [DataMember]
    [Name("Dogfight - Path Distance - Start")]
    [MinMax(0.0f, 50f, 100)]
    public float DOGFIGHT_PATH_DIST_START = 10;

    [DataMember]
    [Name("Dogfight - Time Since Seen - End")]
    [MinMax(0.0f, 50f, 100)]
    public float DOGFIGHT_TIMESINCESEEN_START = 1;

    [DataMember]
    [Name("Dogfight - Path Distance - End")]
    [MinMax(0.0f, 50f, 100)]
    public float DOGFIGHT_PATH_DIST_END = 15;

    [DataMember]
    [Name("Dogfight - Time Since Seen - End")]
    [MinMax(0.0f, 60f, 100)]
    public float DOGFIGHT_TIMESINCESEEN_END = 8;

    [DataMember]
    [Name("Hold Ground Base Time")]
    [Description(
        "The base time, before modifiers, that a personality will stand their ground and shoot or return fire on an enemy if caught out of cover."
    )]
    [Advanced]
    [MinMax(0, 3f, 10)]
    public float HoldGroundBaseTime = 1f;

    [DataMember]
    [Advanced]
    [MinMax(0f, 5f, 100)]
    public float HoldGroundMinRandom = 0.66f;

    [DataMember]
    [Advanced]
    [MinMax(0f, 5f, 100)]
    public float HoldGroundMaxRandom = 1.5f;

    [DataMember]
    [Name("Suppression Resistance")]
    [Description(
        "Higher = Less affected by suppression. A Value of 0 means No Resistance. "
            + "A Value of 1 means Full Resistance. "
            + "The final resistance number is the mid-point between their personality and bot type resistance. "
            + "So a value of 0.25 for personality and a value of 0.75 for bot type would result in 0.5"
    )]
    [MinMax(0.0f, 1f, 100)]
    public float SuppressionResistance = 0f;

    [DataMember]
    [Name("Enemy Suppression Toggle")]
    [Category("Enemy Suppression")]
    public bool TARGET_SUPPRESS_TOGGLE = true;

    [DataMember]
    [Name("Suppression Distance - Close")]
    [Category("Enemy Suppression")]
    [Description(
        "If a enemy's visible path point is closer than this to where a bot thinks they are, they can suppress without checking the angle"
    )]
    [MinMax(0f, 10f, 100f)]
    public float TARGET_SUPPRESS_DIST = 3f;

    [DataMember]
    [Name("Suppression Distance - Far")]
    [Category("Enemy Suppression")]
    [Description(
        "If a enemy's visible path point is closer than this to where a bot thinks they are, they can suppress after checking the angle."
    )]
    [MinMax(0f, 30f, 100f)]
    public float TARGET_SUPPRESS_DIST_MAX = 12f;

    [DataMember]
    [Name("Suppression Distance - Far Angle")]
    [Category("Enemy Suppression")]
    [Description(
        "If the horizontal angle from an enemy visible path point to where their last known position is less than this, they can suppress."
    )]
    [MinMax(0f, 180f, 1f)]
    public float MAX_TARGET_SUPPRESS_ANGLE = 45f;

    [DataMember]
    [Category("Enemy Suppression")]
    [MinMax(0f, 180f, 10f)]
    public float TimeSinceSeenToSuppress = 3f;

    [DataMember]
    [Category("Enemy Suppression")]
    [MinMax(0f, 180f, 10f)]
    public float TimeSinceShotAtToSuppress = 12f;

    [DataMember]
    [Category("Enemy Suppression")]
    [MinMax(0f, 180f, 10f)]
    public float TimeSinceShotToSuppress = 12f;

    [DataMember]
    [Category("Enemy Sniper Reaction")]
    [Description("If a bot thinks it is under fire from a sniper, they will always want to sprint to cover.")]
    [Name("Always Sprint")]
    public bool ENEMYSNIPER_ALWAYS_SPRINT_COVER = true;

    [DataMember]
    [Category("Enemy Sniper Reaction")]
    [Description("If a bot thinks it is under fire from a sniper, they will always sprint while seeking that sniper.")]
    [Name("Always Sprint")]
    public bool ENEMYSNIPER_ALWAYS_SPRINT_SEARCH = true;

    [DataMember]
    [Category("Enemy Sniper Reaction")]
    [Name("Distance Under Fire")]
    [Description("If an enemy is further than this distance, in meters. They will be considered a sniper if shooting at a bot.")]
    [MinMax(30f, 250f, 1f)]
    public float ENEMYSNIPER_DISTANCE = 85f;

    [DataMember]
    [Category("Enemy Sniper Reaction")]
    [Name("Distance Enemy is no longer Sniper")]
    [Description(
        "If an enemy is closer than this distance, in meters. They will no longer be considered a sniper if they previously were."
    )]
    [MinMax(30f, 250f, 1f)]
    public float ENEMYSNIPER_DISTANCE_END = 75f;
}
