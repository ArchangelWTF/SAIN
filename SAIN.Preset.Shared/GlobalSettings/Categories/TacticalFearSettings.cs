using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;
using SAIN.Preset.Shared.Models.Preset.Personalities;

namespace SAIN.Preset.Shared.GlobalSettings.Categories;

[DataContract]
public sealed class TacticalFearSettings : SAINSettingsBase<TacticalFearSettings>, ISAINSettings
{
    [Description(
        "Lets injury, suppression and squad losses make bots more cautious in a fight. Each personality has its own starting fear."
    )]
    [DataMember, Name("Enable tactical fear")]
    public bool Enabled = true;

    [Description("Scales the final fear level across all personalities. At 0, combat pressure adds no fear.")]
    [DataMember, Name("Fear multiplier"), MinMax(0, 3)]
    public double Multiplier = 1;

    [Description("Raise this to make missing health cause more fear. An uninjured bot gets no fear from this setting.")]
    [DataMember, Name("Injury contribution"), MinMax(0, 1)]
    public double Injury = .25;

    [Description("How much extra fear a bot feels after a nearby squadmate dies.")]
    [DataMember, Name("Nearby squad death contribution"), MinMax(0, 1)]
    public double AllyDeath = .30;

    [Description("How many seconds a squadmate's death continues to affect the bot's fear.")]
    [DataMember, Name("Squad death memory (s)"), MinMax(1, 120)]
    public double DeathMemory = 30;

    [Description("Raise this to give the bot more fear when known enemies outnumber its side.")]
    [DataMember, Name("Outnumbered contribution"), MinMax(0, 1)]
    public double Outnumbered = .15;

    [Description("How much extra fear the bot feels under heavy suppression.")]
    [DataMember, Name("Heavy suppression contribution"), MinMax(0, 1)]
    public double HeavySuppression = .10;

    [Description("Fear level at which the bot counts as panicked. Lower values make it reach that point sooner.")]
    [DataMember, Name("Panic threshold"), MinMax(.01f, 1f)]
    public double PanicThreshold = .75;

    [Description("Starting fear for this personality before anything happens in the encounter.")]
    [DataMember, Name("Base fear by personality")]
    public Dictionary<EPersonality, double> Base = new()
    {
        [EPersonality.Coward] = .35,
        [EPersonality.Timmy] = .20,
        [EPersonality.Rat] = .20,
        [EPersonality.Normal] = .10,
        [EPersonality.SnappingTurtle] = .10,
        [EPersonality.Chad] = .05,
        [EPersonality.GigaChad] = 0,
        [EPersonality.Wreckless] = 0,
    };

    [Description("How strongly injury, losses and other pressure change fear for this personality.")]
    [DataMember, Name("Fear sensitivity by personality")]
    public Dictionary<EPersonality, double> Sensitivity = new()
    {
        [EPersonality.Coward] = 1.5,
        [EPersonality.Timmy] = 1.3,
        [EPersonality.Rat] = 1.2,
        [EPersonality.Normal] = 1,
        [EPersonality.SnappingTurtle] = .9,
        [EPersonality.Chad] = .6,
        [EPersonality.GigaChad] = .4,
        [EPersonality.Wreckless] = .3,
    };

    [OnDeserialized]
    private void OnDeserialized(StreamingContext _)
    {
        Update();
    }

    public override void Update()
    {
        Multiplier = Bound(Multiplier, 0, 3, 1);
        Injury = Bound(Injury, 0, 1, .25);
        AllyDeath = Bound(AllyDeath, 0, 1, .30);
        DeathMemory = Bound(DeathMemory, 1, 120, 30);
        Outnumbered = Bound(Outnumbered, 0, 1, .15);
        HeavySuppression = Bound(HeavySuppression, 0, 1, .10);
        PanicThreshold = Bound(PanicThreshold, .01, 1, .75);
        var defaults = new TacticalFearSettings();
        Base ??= new();
        Sensitivity ??= new();
        foreach (var pair in defaults.Base)
        {
            Base[pair.Key] = Base.TryGetValue(pair.Key, out double value) ? Bound(value, 0, 1, pair.Value) : pair.Value;
            double fallback = defaults.Sensitivity[pair.Key];
            Sensitivity[pair.Key] = Sensitivity.TryGetValue(pair.Key, out value) ? Bound(value, 0, 3, fallback) : fallback;
        }
    }

    private static double Bound(double value, double min, double max, double fallback)
    {
        return double.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;
    }
}
