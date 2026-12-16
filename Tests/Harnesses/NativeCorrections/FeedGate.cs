internal partial class FeedGate
{
    private sealed class Weapon { public int ChamberAmmoCount; public bool Wrong; }
    private sealed class BotWeaponManager
    {
        public Weapon CurrentWeapon = new();
        public BotWeaponManager Selector=>this; public BotWeaponManager _owner=>this;
        public float CriticalBulletCount;
        public string ProfileId=>"test";
    }
    private sealed class SAINPlugin
    {
        public static SAINPlugin LoadedPreset=new();
        public SAINPlugin GlobalSettings=>this; public SAINPlugin General=>this; public SAINPlugin TacticalLoadout=>this;
        public bool CheckMagazineGain;
    }
    private static class SAINEnableClass { public static bool GetSAIN(string id,out string bot){bot=id;return true;} }
    private static class TacticalRoleScope { public static bool Own; public static bool OwnsNativeCorrections(string bot)=>Own; }
    private static class ReloadMagazineGain
    {
        public static int Reads;
        public static bool NonfeedingMagazine(Weapon w){ Reads++; return w.Wrong; }
    }
    internal static void Verify(Action<bool,string> check)
    {
        var m = new BotWeaponManager();
        foreach(bool native in new[]{false,true})
        foreach(bool own in new[]{false,true})
        foreach(bool enabled in new[]{false,true})
        foreach(bool wrong in new[]{false,true})
        foreach(int chamber in new[]{0,1,2})
        foreach(int critical in new[]{0,1})
        {
            m.CurrentWeapon.Wrong=wrong; m.CurrentWeapon.ChamberAmmoCount=chamber; m.CriticalBulletCount=critical;
            TacticalRoleScope.Own=own;SAINPlugin.LoadedPreset.CheckMagazineGain=enabled;
            bool result=native;
            ReloadMagazineGain.Reads=0;
            CheckFeed(m,ref result);
            check(result==(native && !(own && enabled && wrong && chamber<=critical)) &&
                ReloadMagazineGain.Reads==(native && own && enabled && chamber<=critical ? 1:0),
                "Preserve native result, last chambered round and exempt actors");
        }
    }
}
