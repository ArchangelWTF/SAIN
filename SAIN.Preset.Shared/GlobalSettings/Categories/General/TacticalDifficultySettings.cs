using System.Collections.Generic;
using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;
using SAIN.Preset.Shared.Models.Preset.Personalities;
using SAIN.Preset.Shared.Tactics;

namespace SAIN.Preset.Shared.GlobalSettings.Categories.General;

public partial class GeneralSettings
{
    [DataMember, Name("Tactical difficulty")]
    public TacticalDifficultySettings TacticalDifficulty = new();
}

public sealed class TacticalDifficultySettings
{
    [DataMember, Name("Squad assault participation (%)"), MinMax(0f, 100f)]
    [Description("A squad member uses its personality's chance when choosing its role for a new opportunity.")]
    [DifficultyValue("SquadStorm", DifficultyScale.Chance)]
    public Dictionary<EPersonality, double> AssaultChance = new()
    {
        [EPersonality.GigaChad] = 100,
        [EPersonality.Chad] = 100,
        [EPersonality.Wreckless] = 100,
        [EPersonality.Normal] = 80,
        [EPersonality.Timmy] = 60,
        [EPersonality.Rat] = 35,
        [EPersonality.SnappingTurtle] = 35,
        [EPersonality.Coward] = 10,
    };

    [DataMember, Name("Squad assault retry (s)"), MinMax(0f, 180f)]
    [Description("Time before the same squad can start another coordinated assault.")]
    [DifficultyValue("SquadStorm.Retry", DifficultyScale.Delay)]
    public float AssaultRetry = 20;

    [DataMember, Name("Corner chase chance (%)"), MinMax(0f, 100f)]
    [Description("Chance for this personality to pursue a contact it just lost around a corner.")]
    [DifficultyValue("CornerChase.Chances", DifficultyScale.Chance)]
    public Dictionary<EPersonality, double> ChaseChance = new()
    {
        [EPersonality.GigaChad] = 90,
        [EPersonality.Chad] = 75,
        [EPersonality.Wreckless] = 85,
        [EPersonality.Normal] = 40,
        [EPersonality.Timmy] = 0,
        [EPersonality.Rat] = 0,
        [EPersonality.SnappingTurtle] = 0,
        [EPersonality.Coward] = 0,
    };

    [DataMember, Name("Corner chase cooldown (s)"), MinMax(0f, 30f)]
    [Description("Minimum time between corner chase opportunities for the same bot.")]
    [DifficultyValue("CornerChase.Cooldown", DifficultyScale.Delay)]
    public float ChaseCooldown;

    [DataMember, Name("Corner prefire chance (%)"), Description("Chance to prefire an eligible corner."), MinMax(0f, 100f)]
    [DifficultyValue("CornerPrefire.Chance", DifficultyScale.Chance)]
    public float PrefireChance = 60f;

    [DataMember, Name("Corner peek chance (%)"), Description("Chance to start a peek after choosing a combat step."), MinMax(0f, 100f)]
    [DifficultyValue("CornerPeek.Chance", DifficultyScale.Chance)]
    public float PeekChance = 50f;

    [
        DataMember,
        Name("Shortest corner peek cooldown (s)"),
        Description("Lower bound of the delay between peek sequences."),
        MinMax(2f, 15f)
    ]
    [DifficultyValue("CornerPeek.CooldownMin", DifficultyScale.Delay)]
    public float PeekCooldownMin = 4f;

    [DataMember, Name("Longest corner peek cooldown (s)"), Description("Upper bound of the delay between peek sequences."), MinMax(2f, 15f)]
    [DifficultyValue("CornerPeek.CooldownMax", DifficultyScale.Delay)]
    public float PeekCooldownMax = 6f;

    [DataMember, Name("Combat lean chance (%)"), Description("Chance to lean during eligible contact."), MinMax(0f, 100f)]
    [DifficultyValue("CombatLean.Chance", DifficultyScale.Chance)]
    public float LeanChance = 60f;

    [
        DataMember,
        Name("Shortest combat lean cooldown (s)"),
        Description("Lower bound of the delay between lean sequences."),
        MinMax(1f, 15f)
    ]
    [DifficultyValue("CombatLean.CooldownMin", DifficultyScale.Delay)]
    public float LeanCooldownMin = 2f;

    [DataMember, Name("Longest combat lean cooldown (s)"), Description("Upper bound of the delay between lean sequences."), MinMax(1f, 15f)]
    [DifficultyValue("CombatLean.CooldownMax", DifficultyScale.Delay)]
    public float LeanCooldownMax = 4f;

    [DataMember, Name("Cover feint peek chance (%)"), Description("Chance to try a feigned peek from cover."), MinMax(0f, 100f)]
    [DifficultyValue("CoverFeint.PeekChance", DifficultyScale.Chance)]
    public float FeintPeekChance = 35f;

    [DataMember, Name("Cover feint magazine chance (%)"), Description("Chance to attempt a magazine feint."), MinMax(0f, 100f)]
    [DifficultyValue("CoverFeint.MagazineChance", DifficultyScale.Chance)]
    public float FeintMagazineChance = 30f;

    [DataMember, Name("Cover feint retry delay (s)"), Description("Delay before testing another feint."), MinMax(10f, 90f)]
    [DifficultyValue("CoverFeint.RetryDelay", DifficultyScale.Delay)]
    public float FeintRetry = 20f;

    [
        DataMember,
        Name("Outdoor relocation chance (%)"),
        Description("Chance to try changing cover outdoors when the action is eligible."),
        MinMax(0f, 100f)
    ]
    [DifficultyValue("OutdoorRelocation.Chance", DifficultyScale.Chance)]
    public float RelocationChance = 70f;

    [
        DataMember,
        Name("Outdoor relocation retry delay (s)"),
        Description("Delay before considering a new outdoor relocation."),
        MinMax(10f, 90f)
    ]
    [DifficultyValue("OutdoorRelocation.RetryDelay", DifficultyScale.Delay)]
    public float RelocationRetry = 20f;

    [DataMember, Name("Jump shot chance (%)"), Description("Chance to attempt a shot during an eligible tactical jump."), MinMax(0f, 100f)]
    [DifficultyValue("TacticalJump.AirShotChance", DifficultyScale.Chance)]
    public float AirShotChance = 25f;

    [
        DataMember,
        Name("Stationary contact bonus"),
        Description("Percentage points added after the last known contact position has stayed put."),
        MinMax(0f, 100f)
    ]
    [DifficultyValue("GrenadeJudgment.CampBonus", DifficultyScale.Chance)]
    public float CampBonus = 30f;

    [
        DataMember,
        Name("Indoor contact bonus"),
        Description("Percentage points added for a personally observed indoor contact."),
        MinMax(0f, 100f)
    ]
    [DifficultyValue("GrenadeJudgment.RoomBonus", DifficultyScale.Chance)]
    public float RoomBonus = 10f;

    [
        DataMember,
        Name("Vulnerable contact bonus"),
        Description("Percentage points added for an observed vulnerable action."),
        MinMax(0f, 100f)
    ]
    [DifficultyValue("GrenadeJudgment.VulnerableBonus", DifficultyScale.Chance)]
    public float VulnerableBonus = 15f;

    [
        DataMember,
        Name("Shortest throw retry (s)"),
        Description("Lower bound of the delay before drawing a new throw decision."),
        MinMax(1f, 15f)
    ]
    [DifficultyValue("GrenadeJudgment.RetryMin", DifficultyScale.Delay)]
    public float ThrowRetryMin = 3f;

    [
        DataMember,
        Name("Longest throw retry (s)"),
        Description("Upper bound of the delay before drawing a new throw decision."),
        MinMax(1f, 30f)
    ]
    [DifficultyValue("GrenadeJudgment.RetryMax", DifficultyScale.Delay)]
    public float ThrowRetryMax = 6f;
}
