using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;

namespace SAIN.Preset.Shared.GlobalSettings.Categories.General;

[DataContract]
public class BushSuppressionSettings : SAINSettingsBase<BushSuppressionSettings>, ISAINSettings
{
    [Description("After losing sight of an enemy, a bot may fire a short burst at a sound it hears in a nearby bush.")]
    [DataMember, Name("Suppressive fire into bushes")]
    public bool Enabled = true;

    [Description("Chance to fire when the bot hears leaves rustling near the enemy's last known position.")]
    [DataMember, Name("Chance after rustling (%)"), MinMax(0f, 100f, 1f)]
    public float RustleChance = 40f;

    [Description("Chance to return fire when the bot hears a shot from the bush. Shots during the cooldown are ignored.")]
    [DataMember, Name("Chance after gunfire (%)"), MinMax(0f, 100f, 1f)]
    public float GunshotChance = 65f;

    [Description("How far away the bush can be. Increasing this does not improve the bot's hearing.")]
    [DataMember, Name("Maximum distance (m)"), MinMax(2f, 100f, 1f)]
    public float MaxDistance = 35f;

    [Description("How long the bot waits before reacting to another sound in bushes, even if it chose not to fire.")]
    [DataMember, Name("Cooldown (s)"), MinMax(.5f, 30f, 10f)]
    public float Cooldown = 4f;

    [Description(
        "Lower values tighten the bot's aim around the sound. Even at zero, it can misjudge where the sound came from."
    )]
    [DataMember, Name("Aim radius (m)"), MinMax(0f, 5f, 100f)]
    public float AimRadius = 1.1f;
}
