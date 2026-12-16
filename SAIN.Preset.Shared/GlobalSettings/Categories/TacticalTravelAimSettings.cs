using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;

namespace SAIN.Preset.Shared.GlobalSettings.Categories;

[DataContract]
public sealed class TacticalTravelAimSettings : SAINSettingsBase<TacticalTravelAimSettings>, ISAINSettings
{
    [Description("Lets a moving bot lower its sights when it has no immediate reason to keep aiming.")]
    [DataMember, Name("Lower sights during tactical movement")]
    public bool Enabled = true;

    [Description("Allows the bot to lower its sights on the way to cover.")]
    [DataMember, Name("Moving to cover")]
    public bool Cover = true;

    [Description("Allows the bot to lower its sights while retreating from an enemy.")]
    [DataMember, Name("Retreating")]
    public bool Retreat = true;

    [Description("Allows the bot to lower its sights as it runs from a grenade.")]
    [DataMember, Name("Avoiding a grenade")]
    public bool Flee = true;

    [Description("Allows the bot to lower its sights while closing on a contact.")]
    [DataMember, Name("Pushing a contact")]
    public bool Push = true;

    [Description("Seconds after firing that a bot must keep its sights up before it can lower them while moving.")]
    [DataMember, Name("Time after shooting (s)"), MinMax(.1f, 1f)]
    public float SinceShot = .3f;

    [Description("Seconds the bot waits before lowering its sights again after it had to raise them.")]
    [DataMember, Name("Time before lowering again (s)"), MinMax(.2f, 1f)]
    public float Stability = .4f;

    [Description("Seconds between checks of whether the bot's current movement allows lowered sights.")]
    [DataMember, Name("Movement check interval (s)"), MinMax(.05f, .2f)]
    public float Refresh = .1f;

    [OnDeserialized]
    private void OnDeserialized(StreamingContext _)
    {
        Update();
    }

    public override void Update()
    {
        SinceShot = PerceptionBounds.Clamp(SinceShot, .1f, 1, .3f);
        Stability = PerceptionBounds.Clamp(Stability, .2f, 1, .4f);
        Refresh = PerceptionBounds.Clamp(Refresh, .05f, .2f, .1f);
    }
}
