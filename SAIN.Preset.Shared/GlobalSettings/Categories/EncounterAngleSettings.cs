using System;
using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;

namespace SAIN.Preset.Shared.GlobalSettings.Categories;

[DataContract]
public sealed class EncounterAngleSettings : SAINSettingsBase<EncounterAngleSettings>, ISAINSettings
{
    [Description("If an enemy repeatedly peeks from the same spot, the bot can hold that angle and wait for another peek.")]
    [DataMember, Name("Remember an opponent peeking the same angle")]
    public bool Enabled = true;

    [Description("How many separate sightings at the same spot count as a repeated peek.")]
    [DataMember, Name("Appearances required"), MinMax(2, 10)]
    public int Appearances = 3;

    [Description("How many seconds can pass while the bot counts sightings toward a repeated peek.")]
    [DataMember, Name("Observation window (s)"), MinMax(3f, 60f)]
    public float Window = 20;

    [Description("Horizontal distance in metres that two sightings can differ and still count as the same peek.")]
    [DataMember, Name("Horizontal tolerance (m)"), MinMax(.5f, 3f)]
    public float PositionTolerance = 2;

    [Description("Vertical distance in metres that two sightings can differ and still count as the same angle.")]
    [DataMember, Name("Vertical tolerance (m)"), MinMax(.25f, 1.5f)]
    public float HeightTolerance = 1;

    [Description("How long the enemy must stay visible, in seconds, for a peek to count.")]
    [DataMember, Name("Confirm sight after (s)"), MinMax(.1f, 1f)]
    public float SightConfirmation = .2f;

    [Description("How long the enemy must disappear, in seconds, before another sighting counts as a new peek.")]
    [DataMember, Name("Confirm disappearance after (s)"), MinMax(.2f, 3f)]
    public float SightLoss = .5f;

    [Description("Largest boost that repeated peeks can give the bot's preference for holding that angle.")]
    [DataMember, Name("Maximum Hold score bonus"), MinMax(0f, 25f)]
    public float ScoreCap = 15;

    [Description("Seconds the bot remembers a repeated peek angle before forgetting it.")]
    [DataMember, Name("Forget angle after (s)"), MinMax(3f, 60f)]
    public float Retention = 30;

    [OnDeserialized]
    private void OnDeserialized(StreamingContext context)
    {
        Update();
    }

    public override void Update()
    {
        Appearances = Math.Clamp(Appearances, 2, 10);
        Window = PerceptionBounds.Clamp(Window, 3, 60, 20);
        PositionTolerance = PerceptionBounds.Clamp(PositionTolerance, .5f, 3, 2);
        HeightTolerance = PerceptionBounds.Clamp(HeightTolerance, .25f, 1.5f, 1);
        SightConfirmation = PerceptionBounds.Clamp(SightConfirmation, .1f, 1, .2f);
        SightLoss = PerceptionBounds.Clamp(SightLoss, .2f, 3, .5f);
        ScoreCap = PerceptionBounds.Clamp(ScoreCap, 0, 25, 15);
        Retention = PerceptionBounds.Clamp(Retention, 3, 60, 30);
    }
}
