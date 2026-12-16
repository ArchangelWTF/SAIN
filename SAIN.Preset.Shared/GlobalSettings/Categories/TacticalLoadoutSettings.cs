using System.Runtime.Serialization;
using SAIN.Preset.Shared.Attributes;

namespace SAIN.Preset.Shared.GlobalSettings.Categories;

[DataContract]
public sealed class TacticalLoadoutSettings : SAINSettingsBase<TacticalLoadoutSettings>, ISAINSettings
{
    [Description("Lets the bot use its current weapon and sights to judge a comfortable fighting distance.")]
    [DataMember, Name("Use equipped weapon in combat decisions")]
    public bool Enabled = true;

    [Description("Preferred fighting distance in metres when the bot is using a pistol.")]
    [DataMember, Name("Pistol range (m)"), MinMax(3f, 150f)]
    public float Pistol = 8;

    [Description("Preferred fighting distance in metres when the bot is using a shotgun.")]
    [DataMember, Name("Shotgun range (m)"), MinMax(3f, 150f)]
    public float Shotgun = 8;

    [Description("Preferred fighting distance in metres when the bot is using a submachine gun.")]
    [DataMember, Name("SMG range (m)"), MinMax(3f, 150f)]
    public float Smg = 12;

    [Description("Preferred fighting distance in metres for a rifle with iron sights.")]
    [DataMember, Name("Rifle range with iron sights (m)"), MinMax(3f, 150f)]
    public float RifleIron = 20;

    [Description("Preferred fighting distance in metres for a rifle with a red-dot sight.")]
    [DataMember, Name("Rifle range with red dot (m)"), MinMax(3f, 150f)]
    public float RifleDot = 25;

    [Description("Preferred fighting distance in metres for a rifle with a magnified optic.")]
    [DataMember, Name("Scoped rifle range (m)"), MinMax(3f, 150f)]
    public float RifleScope = 35;

    [Description("Preferred fighting distance in metres for a marksman rifle without a scope.")]
    [DataMember, Name("Marksman rifle range (m)"), MinMax(3f, 150f)]
    public float DmrIron = 30;

    [Description("Preferred fighting distance in metres for a marksman rifle fitted with a scope.")]
    [DataMember, Name("Scoped marksman rifle range (m)"), MinMax(3f, 150f)]
    public float DmrScope = 50;

    [Description("Preferred fighting distance in metres for a sniper rifle without a scope.")]
    [DataMember, Name("Sniper rifle range (m)"), MinMax(3f, 150f)]
    public float BoltIron = 40;

    [Description("Preferred fighting distance in metres for a sniper rifle fitted with a scope.")]
    [DataMember, Name("Scoped sniper rifle range (m)"), MinMax(3f, 150f)]
    public float BoltScope = 70;

    [Description("Before a voluntary reload, the bot checks whether swapping magazines would actually give it more usable rounds.")]
    [DataMember, Name("Keep a magazine with more usable rounds")]
    public bool CheckMagazineGain = true;

    [Description("Lets a bot change weapons to suit a close threat, a longer shot or a fight indoors.")]
    [DataMember, Name("Switch weapons for close threats, range and indoor combat")]
    public bool TacticalWeaponSwitch = true;

    [Description("Bots use shorter bursts for suppressive fire so they can keep ammunition for the next engagement.")]
    [DataMember, Name("Fire suppression in short bursts and keep ammunition in reserve")]
    public bool DisciplineSuppression = true;

    [Description("A bot facing a close threat can postpone a voluntary reload until it reaches cover.")]
    [DataMember, Name("Delay discretionary reloads while facing a close threat outside cover")]
    public bool UseReloadTiming = true;

    [Description("Lets the bot clear a reload that is still marked as active after the actual reload has stopped.")]
    [DataMember, Name("Recover stale reload flags")]
    public bool RecoverStaleReload = true;

    [Description("Seconds before a bot can treat an apparently stuck reload as stale.")]
    [DataMember, Name("Stale reload timeout (seconds)"), MinMax(2f, 20f)]
    public float StaleReloadSeconds = 6f;

    [Description("Lets marksman and sniper rifles settle more quickly between shots.")]
    [DataMember, Name("Faster marksman and sniper recoil recovery")]
    public bool FasterRifleRecovery = false;

    [Description("Scales how quickly a marksman rifle settles after a shot. Raise it for faster recovery.")]
    [DataMember, Name("Marksman recovery multiplier"), MinMax(1f, 3f)]
    public float MarksmanRecovery = 3f;

    [Description("Scales how quickly a sniper rifle settles after a shot. Raise it for faster recovery.")]
    [DataMember, Name("Sniper recovery multiplier"), MinMax(1f, 3f)]
    public float SniperRecovery = 3f;

    [Description("Lets a bot drop the current magazine to reload quickly in an emergency.")]
    [DataMember, Name("Emergency magazine drops")]
    public bool EmergencyReload = true;

    [Description("Lets a bot return for a magazine it dropped once it is safe to do so.")]
    [DataMember, Name("Recover discarded magazines")]
    public bool RecoverMagazine = true;

    [Description("Farthest distance in metres a bot will consider for picking up its dropped magazine.")]
    [DataMember, Name("Maximum magazine recovery distance (meters)"), MinMax(1.5f, 60f)]
    public float MagazineRecoveryDistance = 15f;

    [OnDeserialized]
    private void OnDeserialized(StreamingContext _)
    {
        Update();
    }

    public override void Update()
    {
        StaleReloadSeconds = float.IsFinite(StaleReloadSeconds) ? System.Math.Clamp(StaleReloadSeconds, 2f, 20f) : 6f;
        MarksmanRecovery = float.IsFinite(MarksmanRecovery) ? System.Math.Clamp(MarksmanRecovery, 1f, 3f) : 3f;
        SniperRecovery = float.IsFinite(SniperRecovery) ? System.Math.Clamp(SniperRecovery, 1f, 3f) : 3f;
        MagazineRecoveryDistance = float.IsFinite(MagazineRecoveryDistance) ? System.Math.Clamp(MagazineRecoveryDistance, 1.5f, 60f) : 15f;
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

    private static float Bound(float value, float fallback)
    {
        return float.IsFinite(value) ? System.Math.Clamp(value, 3f, 150f) : fallback;
    }
}
