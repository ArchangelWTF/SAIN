using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;

namespace SAIN.Preset.Shared.GlobalSettings.Categories;

[DataContract]
public sealed class TacticalLoadoutSettings : SAINSettingsBase<TacticalLoadoutSettings>, ISAINSettings
{
    [DataMember, Name("Use equipped weapon in combat decisions")]
    public bool Enabled = true;

    [DataMember, Name("Pistol range (m)"), MinMax(3f, 150f)] public float Pistol = 8;
    [DataMember, Name("Shotgun range (m)"), MinMax(3f, 150f)] public float Shotgun = 8;
    [DataMember, Name("SMG range (m)"), MinMax(3f, 150f)] public float Smg = 12;
    [DataMember, Name("Rifle range with iron sights (m)"), MinMax(3f, 150f)] public float RifleIron = 20;
    [DataMember, Name("Rifle range with red dot (m)"), MinMax(3f, 150f)] public float RifleDot = 25;
    [DataMember, Name("Scoped rifle range (m)"), MinMax(3f, 150f)] public float RifleScope = 35;
    [DataMember, Name("Marksman rifle range (m)"), MinMax(3f, 150f)] public float DmrIron = 30;
    [DataMember, Name("Scoped marksman rifle range (m)"), MinMax(3f, 150f)] public float DmrScope = 50;
    [DataMember, Name("Sniper rifle range (m)"), MinMax(3f, 150f)] public float BoltIron = 40;
    [DataMember, Name("Scoped sniper rifle range (m)"), MinMax(3f, 150f)] public float BoltScope = 70;

    [OnDeserialized]
    private void OnDeserialized(StreamingContext _) => Update();

    public override void Update()
    {
        Pistol = Bound(Pistol, 8);
        Shotgun = Bound(Shotgun, 8);
        Smg = Bound(Smg, 12);
        RifleIron = Bound(RifleIron, 20);
        RifleDot = Bound(RifleDot, 25);
        RifleScope = Bound(RifleScope, 35);
        DmrIron = Bound(DmrIron, 30);
        DmrScope = Bound(DmrScope, 50);
        BoltIron = Bound(BoltIron, 40);
        BoltScope = Bound(BoltScope, 70);
    }

    private static float Bound(float value, float fallback) =>
        float.IsFinite(value) ? System.Math.Clamp(value, 3f, 150f) : fallback;
}
