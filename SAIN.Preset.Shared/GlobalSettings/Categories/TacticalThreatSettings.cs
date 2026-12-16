using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;

namespace SAIN.Preset.Shared.GlobalSettings.Categories;

[DataContract]
public sealed class TacticalThreatSettings : SAINSettingsBase<TacticalThreatSettings>, ISAINSettings
{
    [Description("Lets a bot switch between known enemies based on immediate danger, recent hits and nearby movement.")]
    [DataMember, Name("Prioritize known threats")]
    public bool Enabled = true;

    [Description("Seconds between reviews of which known enemy is the most urgent threat.")]
    [DataMember, Name("Target review interval (s)"), MinMax(.1f, 2)]
    public float Interval = .25f;

    [Description("Seconds the bot normally sticks with its chosen target before switching again.")]
    [DataMember, Name("Keep a selected target (s)"), MinMax(0, 10)]
    public float Commitment = 2;

    [Description("Seconds a recent hit from an enemy counts toward that enemy's priority.")]
    [DataMember, Name("Remember a hit (s)"), MinMax(.25f, 10)]
    public float HitMemory = 3;

    [Description("Seconds recent incoming fire counts toward the shooter's priority.")]
    [DataMember, Name("Remember incoming fire (s)"), MinMax(.25f, 10)]
    public float ShotMemory = 2;

    [Description("A visible enemy within this many metres gets priority as a nearby threat.")]
    [DataMember, Name("Nearby visible threat (m)"), MinMax(1, 30)]
    public float CloseDistance = 15;

    [Description("Enemies within this many metres count as an immediate threat when the bot chooses a target.")]
    [DataMember, Name("Immediate threat (m)"), MinMax(1, 30)]
    public float ImmediateDistance = 6;

    [Description("Maximum distance in metres for heard footsteps to affect which enemy the bot prioritizes.")]
    [DataMember, Name("Nearby footsteps (m)"), MinMax(1, 20)]
    public float FootstepDistance = 10;

    [Description("Seconds a recent footstep can influence the bot's choice of target.")]
    [DataMember, Name("Remember footsteps (s)"), MinMax(.1f, 5)]
    public float FootstepMemory = 1.5f;

    [OnDeserialized]
    private void OnDeserialized(StreamingContext _)
    {
        Update();
    }

    public override void Update()
    {
        Interval = PerceptionBounds.Clamp(Interval, .1f, 2, .25f);
        Commitment = PerceptionBounds.Clamp(Commitment, 0, 10, 2);
        HitMemory = PerceptionBounds.Clamp(HitMemory, .25f, 10, 3);
        ShotMemory = PerceptionBounds.Clamp(ShotMemory, .25f, 10, 2);
        CloseDistance = PerceptionBounds.Clamp(CloseDistance, 1, 30, 15);
        ImmediateDistance = PerceptionBounds.Clamp(ImmediateDistance, 1, CloseDistance, System.Math.Min(6, CloseDistance));
        FootstepDistance = PerceptionBounds.Clamp(FootstepDistance, 1, 20, 10);
        FootstepMemory = PerceptionBounds.Clamp(FootstepMemory, .1f, 5, 1.5f);
    }
}
