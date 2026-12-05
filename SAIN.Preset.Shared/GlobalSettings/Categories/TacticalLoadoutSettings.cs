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

    [DataMember, Name("Keep a magazine with more usable rounds")]
    public bool CheckMagazineGain = true;

    [DataMember, Name("Switch weapons for close threats, range and indoor combat")]
    public bool TacticalWeaponSwitch = true;

    [DataMember, Name("Fire suppression in short bursts and keep ammunition in reserve")]
    public bool DisciplineSuppression = true;

    [DataMember, Name("Delay discretionary reloads while facing a close threat outside cover")]
    public bool UseReloadTiming = true;

    [DataMember, Name("Recover stale reload flags")]
    public bool RecoverStaleReload = true;

    [DataMember, Name("Stale reload timeout (seconds)"), MinMax(2f, 20f)] public float StaleReloadSeconds = 6f;

    [DataMember, Name("Faster marksman and sniper recoil recovery")]
    public bool FasterRifleRecovery = false;

    [DataMember, Name("Marksman recovery multiplier"), MinMax(1f, 3f)] public float MarksmanRecovery = 3f;
    [DataMember, Name("Sniper recovery multiplier"), MinMax(1f, 3f)] public float SniperRecovery = 3f;

    [DataMember, Name("Emergency magazine drops")] public bool EmergencyReload = true;
    [DataMember, Name("Recover discarded magazines")] public bool RecoverMagazine = true;
    [DataMember, Name("Maximum magazine recovery distance (meters)"), MinMax(1.5f, 60f)]
    public float MagazineRecoveryDistance = 15f;

    [OnDeserialized]
    private void OnDeserialized(StreamingContext _) => Update();

    public override void Update()
    {
        StaleReloadSeconds = float.IsFinite(StaleReloadSeconds) ? System.Math.Clamp(StaleReloadSeconds, 2f, 20f) : 6f;
        MarksmanRecovery = float.IsFinite(MarksmanRecovery) ? System.Math.Clamp(MarksmanRecovery, 1f, 3f) : 3f;
        SniperRecovery = float.IsFinite(SniperRecovery) ? System.Math.Clamp(SniperRecovery, 1f, 3f) : 3f;
        MagazineRecoveryDistance = float.IsFinite(MagazineRecoveryDistance)
            ? System.Math.Clamp(MagazineRecoveryDistance, 1.5f, 60f) : 15f;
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
