using EFT.InventoryLogic;
using SAIN.SAINComponent.Classes.Decision;

internal static class IndoorSupplyCases
{
    internal static void Run(Action<bool,string> check)
    {
        var rifle = new Weapon { Magazine = new Magazine { Count = 9 } };
        var inventory = new InventoryController();
        var reader = new ReturnInventoryRead();
        bool Enough()
        {
            using var scope = reader.Begin();
            return IndoorRifleSupply.Enough(rifle,inventory,scope);
        }
        check(!Enough(),"Nine rounds are below the indoor selection threshold");
        var chamber = new Ammo();
        rifle.Chambers[0].ContainedItem = chamber;
        check(Enough(),"Nine in the magazine plus one in the chamber qualify");
        chamber.IsUsed = true;
        check(!Enough(),"A spent chamber cannot complete the supply");
        rifle.Chambers[0].ContainedItem = null;
        var spare = new Magazine { FitsSlot=false, Count=12 };
        inventory.Reachable.Add(spare);
        check(!Enough(),"A spare that cannot be inserted is unusable");
        spare.FitsSlot=true;
        spare.AmmoCompatible=false;
        check(!Enough(),"A magazine that fits but cannot feed the gun is unusable");
        spare.AmmoCompatible=true;
        check(Enough(),"A fitting, feeding spare qualifies");
        spare.Count=0;
        var loose=new Ammo { IsUsed=true, StackObjectsCount=10 };
        inventory.Reachable.Add(loose);
        check(!Enough(),"Spent loose rounds do not make a rifle viable");
        loose.IsUsed=false;
        loose.Caliber="wrong";
        check(!Enough(),"A fitting empty spare with incompatible loose ammo does not qualify");
        loose.Caliber=chamber.Caliber;
        check(Enough(),"A fitting spare can accept compatible live rounds");
        var sidearm = new Weapon { Magazine = new Magazine { Count=6, AmmoCompatible=true } };
        rifle.Magazine.AmmoCompatible=false;
        rifle.Chambers[0].ContainedItem=new Ammo();
        check(ReloadMagazineGain.Loaded(rifle)==1 && ReloadMagazineGain.NonfeedingMagazine(rifle),"The nonfeeding magazine preserves the final chambered round");
        rifle.Chambers[0].ContainedItem=null;
        check(ReloadMagazineGain.Loaded(rifle)==0 && ReloadMagazineGain.Loaded(sidearm)==6,"After the last shot the secondary is the only loaded weapon");
        rifle.Magazine.AmmoCompatible=true;
        check(ReloadMagazineGain.Loaded(rifle)==9,"A newly exposed compatible round restores the main weapon");
        inventory.Reachable.Clear();
        check(!Enough(),"Removing supplies invalidates the next read");
    }
}
