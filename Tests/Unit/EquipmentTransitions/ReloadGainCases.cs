using EFT;
using SAIN.SAINComponent.Classes.Decision;
using EFT.InventoryLogic;

internal static class ReloadGainCases
{
    internal static void Run(Action<bool, string> check)
    {
        var pump = new Weapon { Magazine = new Magazine { Count = 7, MaxCount = 7 } };
        check(ReloadMagazineGain.HasRoomForLooseAmmo(pump), "An empty chamber takes a loose round");
        pump.Chambers[0].ContainedItem = new Ammo();
        check(!ReloadMagazineGain.HasRoomForLooseAmmo(pump), "A full pump shotgun does not start a loose ammo reload");
        pump.Magazine.Count = 6;
        check(ReloadMagazineGain.HasRoomForLooseAmmo(pump), "One free place in the tube is enough");
        pump.Magazine = null;
        check(!ReloadMagazineGain.HasRoomForLooseAmmo(pump), "A loaded chamber without a magazine has no room");
        check(!ReloadMagazineGain.HasRoomForLooseAmmo(null), "Empty hands have no room");

        var inventory = new InventoryController();
        var gun = new Weapon { Magazine = new Magazine { Count = 22, MaxCount = 30 } };
        var spare = new Magazine { Count = 10, MaxCount = 30 };
        List<Ammo> rounds = null!;
        var spareBuffer = new List<Magazine>();
        var ammoBuffer = new List<Ammo>();
        Magazine candidate = null!;
        bool Hold()
        {
            candidate = spare;
            rounds = null!;
            return ReloadMagazineGain.KeepCurrent(gun, inventory, ref candidate, ref rounds, spareBuffer, ammoBuffer, out _, out _);
        }
        check(Hold() && candidate == null, "Nezys keeps the 22-round mag instead of dropping it for 10");
        gun.Magazine.Count = 13;
        check(Hold(), "ESP-Detection keeps 13 instead of swapping for 10");
        gun.Magazine.Count = 10;
        for (int i = 0; i < 10; i++) check(Hold(), "Repeated equal proposals never begin an animation");
        gun.Magazine.Count = 9;
        check(!Hold() && candidate == spare, "Even one round gained after firing permits an immediate reload");
        gun.Magazine.Count = 10;
        spare.Count = 30;
        check(!Hold(), "A newly looted or refilled spare works without firing");
        spare.Count = 1;
        gun.Magazine.Count = 0;
        check(!Hold(), "One-round emergency reload keeps working");
        gun.Magazine.Count = 22;
        gun.Magazine.AmmoCompatible = false;
        check(!Hold(), "One compatible round replaces a nonfeeding 22-round magazine");
        gun.Magazine.AmmoCompatible = true;
        gun.Chambers[0].RequiredCaliber = "Caliber556x45NATO";
        gun.Magazine.Cartridges._items.Add(new Ammo { Caliber = "wrong", StackObjectsCount = 21 });
        gun.Magazine.Cartridges._items.Add(new Ammo { StackObjectsCount = 1 });
        spare.Count = 2;
        check(!Hold(), "Two compatible rounds beat one feedable round atop 21 incompatible rounds");
        gun.Magazine.Cartridges._items.Clear();
        spare.Count = 30;
        spare.Cartridges._items.Add(new Ammo { Caliber = "wrong", StackObjectsCount = 29 });
        spare.Cartridges._items.Add(new Ammo { StackObjectsCount = 1 });
        var alternative = new Magazine { Count = 24 };
        inventory.Reachable.Add(alternative);
        check(!Hold() && candidate == alternative && spareBuffer.Count == 0, "A bad 30-round spare cannot hide a working 24-round one");
        inventory.Reachable.Clear();
        spare.Cartridges._items.Clear();
        spare.Count = 2;
        gun.MalfState.State = Weapon.EMalfunctionState.Misfire;
        check(!Hold(), "Misfire retains native recovery");
        gun.MalfState.State = Weapon.EMalfunctionState.None;
        gun.ReloadMode = Weapon.EReloadMode.ExternalMagazineWithInternalReloadSupport;
        inventory.Reachable.Add(new Ammo { Caliber = "wrong" });
        check(Hold(), "Hybrid with no loadable loose ammo holds the current mag");
        var stack = new Ammo();
        inventory.Reachable.Add(stack);
        check(!Hold() && candidate == null && rounds.SequenceEqual(new[] { stack }) && ammoBuffer.Count == 0,
            "Hybrid keeps its mag and hands EFT an independent loose-round list");
        gun.ReloadMode = Weapon.EReloadMode.InternalMagazine;
        check(!Hold() && candidate == spare, "Internal loading passes through");
        gun.ReloadMode = Weapon.EReloadMode.OnlyBarrel;
        check(!Hold(), "Single-shell loading passes through");
        gun.ReloadMode = Weapon.EReloadMode.ExternalMagazine;
        gun.Magazine = null!;
        check(!Hold(), "A missing mag can be replaced immediately");
    }
}
