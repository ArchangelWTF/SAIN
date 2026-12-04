using System;
using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;

namespace SAIN.Preset.Shared.GlobalSettings.Categories;

[DataContract]
public sealed class EncounterAngleSettings : SAINSettingsBase<EncounterAngleSettings>, ISAINSettings
{
    [DataMember, Name("Remember an opponent peeking the same angle")] public bool Enabled = true;
    [DataMember, Name("Appearances required"), MinMax(2, 10)] public int Appearances = 3;
    [DataMember, Name("Observation window (s)"), MinMax(3f, 60f)] public float Window = 20;
    [DataMember, Name("Horizontal tolerance (m)"), MinMax(.5f, 3f)] public float PositionTolerance = 2;
    [DataMember, Name("Vertical tolerance (m)"), MinMax(.25f, 1.5f)] public float HeightTolerance = 1;
    [DataMember, Name("Confirm sight after (s)"), MinMax(.1f, 1f)] public float SightConfirmation = .2f;
    [DataMember, Name("Confirm disappearance after (s)"), MinMax(.2f, 3f)] public float SightLoss = .5f;
    [DataMember, Name("Maximum Hold score bonus"), MinMax(0f, 25f)] public float ScoreCap = 15;
    [DataMember, Name("Forget angle after (s)"), MinMax(3f, 60f)] public float Retention = 30;

    [OnDeserialized]
    private void OnDeserialized(StreamingContext context) => Update();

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
