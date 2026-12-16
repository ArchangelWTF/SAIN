using System;
using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;

namespace SAIN.Preset.Shared.GlobalSettings.Categories;

[DataContract]
public sealed class TacticalDeviceSettings : SAINSettingsBase<TacticalDeviceSettings>, ISAINSettings
{
    [Description("Lets the bot switch its weapon light and laser individually as its situation changes.")]
    [DataMember, Name("Control individual weapon lights and lasers")]
    public bool Enabled = true;

    [Description("A bot holding position can turn off its devices to avoid giving away its location to an unseen enemy.")]
    [DataMember, Name("Stay dark when holding a hidden contact")]
    public bool StayDark = true;

    [Description("Seconds after losing contact that the bot can still choose to hold in the dark.")]
    [DataMember, Name("Hidden contact lifetime (s)"), MinMax(1f, 60f)]
    public float ContactLifetime = 60f;

    [Description("Maximum distance in metres to the last known enemy position that can trigger holding in the dark.")]
    [DataMember, Name("Maximum contact distance (m)"), MinMax(5f, 120f)]
    public float ContactRange = 60f;

    [Description("Fastest the bot can move, in metres per second, and still count as holding position in the dark.")]
    [DataMember, Name("Maximum speed while holding (m/s)"), MinMax(0f, 1.2f)]
    public float HoldSpeed = 1.2f;

    [Description("Turns weapon devices off when the bot has been resting outside combat.")]
    [DataMember, Name("Turn devices off while resting outside combat")]
    public bool RestLights = true;

    [Description("Seconds a bot must spend at rest before it can switch its devices off.")]
    [DataMember, Name("Time at rest before switching off (s)"), MinMax(.5f, 15f)]
    public float RestDelay = 2f;

    [Description("Maximum speed in metres per second for the bot to count as resting.")]
    [DataMember, Name("Maximum speed at rest (m/s)"), MinMax(0f, 1f)]
    public float RestSpeed = .5f;

    [Description("Seconds between checks to switch devices off while the bot is resting.")]
    [DataMember, Name("Rest switch-off interval (s)"), MinMax(1f, 120f)]
    public float RestInterval = 10f;

    [Description("Minimum seconds between attempts to switch a weapon device.")]
    [DataMember, Name("Minimum time between commands (s)"), MinMax(.1f, 2f)]
    public float CommandInterval = .25f;

    [Description("Seconds to wait for the device to reach the requested state before counting a failed attempt.")]
    [DataMember, Name("Device confirmation timeout (s)"), MinMax(.1f, 3f)]
    public float ConfirmationTimeout = .8f;

    [Description("How many failed device changes the bot tolerates before it stops trying for a while.")]
    [DataMember, Name("Attempts before pausing"), MinMax(1, 5)]
    public int AttemptsBeforePause = 2;

    [Description("Seconds the bot waits after the first group of failed device changes.")]
    [DataMember, Name("First retry pause (s)"), MinMax(1f, 60f)]
    public float InitialPause = 60f;

    [Description("Maximum seconds the bot waits between retries if its device keeps failing to switch.")]
    [DataMember, Name("Longest retry pause (s)"), MinMax(1f, 600f)]
    public float MaximumPause = 600f;

    [OnDeserialized]
    private void OnDeserialized(StreamingContext _)
    {
        Update();
    }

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
