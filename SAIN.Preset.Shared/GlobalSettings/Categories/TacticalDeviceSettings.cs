using System;
using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;

namespace SAIN.Preset.Shared.GlobalSettings.Categories;

[DataContract]
public sealed class TacticalDeviceSettings : SAINSettingsBase<TacticalDeviceSettings>, ISAINSettings
{
    [DataMember, Name("Control individual weapon lights and lasers")]
    public bool Enabled = true;
    [DataMember, Name("Stay dark when holding a hidden contact")]
    public bool StayDark = true;
    [DataMember, Name("Hidden contact lifetime (s)"), MinMax(1f, 60f)]
    public float ContactLifetime = 60f;
    [DataMember, Name("Maximum contact distance (m)"), MinMax(5f, 120f)]
    public float ContactRange = 60f;
    [DataMember, Name("Maximum speed while holding (m/s)"), MinMax(0f, 1.2f)]
    public float HoldSpeed = 1.2f;
    [DataMember, Name("Turn devices off while resting outside combat")]
    public bool RestLights = true;
    [DataMember, Name("Time at rest before switching off (s)"), MinMax(.5f, 15f)]
    public float RestDelay = 2f;
    [DataMember, Name("Maximum speed at rest (m/s)"), MinMax(0f, 1f)]
    public float RestSpeed = .5f;
    [DataMember, Name("Rest switch-off interval (s)"), MinMax(1f, 120f)]
    public float RestInterval = 10f;
    [DataMember, Name("Minimum time between commands (s)"), MinMax(.1f, 2f)]
    public float CommandInterval = .25f;
    [DataMember, Name("Device confirmation timeout (s)"), MinMax(.1f, 3f)]
    public float ConfirmationTimeout = .8f;
    [DataMember, Name("Attempts before pausing"), MinMax(1, 5)]
    public int AttemptsBeforePause = 2;
    [DataMember, Name("First retry pause (s)"), MinMax(1f, 60f)]
    public float InitialPause = 60f;
    [DataMember, Name("Longest retry pause (s)"), MinMax(1f, 600f)]
    public float MaximumPause = 600f;

    [OnDeserialized]
    private void OnDeserialized(StreamingContext _) => Update();

    public override void Update()
    {
        ContactLifetime = PerceptionBounds.Clamp(ContactLifetime, 1, 60, 60);
        ContactRange = PerceptionBounds.Clamp(ContactRange, 5, 120, 60);
        HoldSpeed = PerceptionBounds.Clamp(HoldSpeed, 0, 1.2f, 1.2f);
        RestDelay = PerceptionBounds.Clamp(RestDelay, .5f, 15, 2);
        RestSpeed = PerceptionBounds.Clamp(RestSpeed, 0, 1, .5f);
        RestInterval = PerceptionBounds.Clamp(RestInterval, 1, 120, 10);
        CommandInterval = PerceptionBounds.Clamp(CommandInterval, .1f, 2f, .25f);
        ConfirmationTimeout = PerceptionBounds.Clamp(ConfirmationTimeout, .1f, 3f, .8f);
        AttemptsBeforePause = Math.Clamp(AttemptsBeforePause, 1, 5);
        InitialPause = PerceptionBounds.Clamp(InitialPause, 1, 60, 60);
        MaximumPause = PerceptionBounds.Clamp(MaximumPause, InitialPause, 600, 600);
    }
}
