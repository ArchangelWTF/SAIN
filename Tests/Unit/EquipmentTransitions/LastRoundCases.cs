using EFT;
using EFT.InventoryLogic;
using SAIN.Components;
using SAIN.SAINComponent.Classes.Decision;
using static EFT.InventoryLogic.EquipmentSlot;

internal static class LastRoundCases
{
    internal static void Run(Action<bool, string> check)
    {
        var reader = new ReturnInventoryRead();
        var inventory = new InventoryController();
        var aks = new Weapon { Well = 1, Magazine = new() { Count = 1, Well = 1 } };
        var reserve = new Weapon { Well = 2, Magazine = new() { Well = 2 } };
        var spare = new Magazine { Count = 10, MaxCount = 10, Well = 2 };
        var actor = new BotComponent();
        var plan = actor.Info.Reserve;
        var player = actor.BotOwner.GetPlayer;
        var selector = actor.BotOwner.WeaponManager.Selector;
        player.Inventory.Equipment.GetSlot(FirstPrimaryWeapon).ContainedItem = aks;
        player.Inventory.Equipment.GetSlot(SecondPrimaryWeapon).ContainedItem = reserve;
        bool Plan(float now) => plan.Plan(aks, reserve, inventory, reader, now);

        check(!LastRoundReserve.Quiet(2, 8, 8, 33), "Under recent fire");
        check(!LastRoundReserve.Quiet(9, 3, 3, 40), "Recently seen at range");
        check(!LastRoundReserve.Quiet(9, 9, 1, 10), "Recently heard nearby");
        check(LastRoundReserve.Quiet(9, 9, 1, 50), "A distant report alone does not block resupply");
        check(LastRoundReserve.Quiet(9, 9, 9, 10), "Old contact is no longer pressure");
        check(!Plan(0), "No accessible spare");
        check(LastRoundReserve.DescribeSpares(aks, inventory, reader) == "none", "Journal distinguishes an absent spare");
        inventory.Reachable.Add(spare);
        spare.Movable = false;
        check(LastRoundReserve.DescribeSpares(reserve, inventory, reader) == "10/10(busy)", "Journal shows an unavailable full spare");
        check(!Plan(2), "A busy magazine is unusable");
        spare.Movable = true;
        spare.AmmoCompatible = false;
        check(LastRoundReserve.DescribeSpares(reserve, inventory, reader) == "0/10", "Journal distinguishes unusable cartridges");
        check(!Plan(4), "Wrong ammunition in the correct magazine");
        spare.AmmoCompatible = true;
        var mainSpare = new Magazine { Count = 5, Well = 1 };
        inventory.Reachable.Add(mainSpare);
        check(LastRoundReserve.DescribeSpares(aks, inventory, reader) == "5/5", "Journal separates the two weapons");
        check(!Plan(6), "Prefer reloading the AKS in hand");
        inventory.Reachable.Remove(mainSpare);
        aks.Magazine.Count = 2;
        check(!Plan(8), "Keep normal selection above the last round");
        aks.Magazine.Count = 1;
        check(Plan(10), "ChuckNorris69_ can prepare his other rifle during a lull");
        selector.EquipmentSlot = SecondPrimaryWeapon;
        player.HandsController = new Player.FirearmController { Item = reserve };
        UnityEngine.Time.time = 11;
        using (new RifleReloadCheck(actor))
        {
            check(!RifleReloadCheck.AllowIdleUpdate(selector), "Do not switch back while bringing up the empty reserve");
            check(!RifleReloadCheck.AllowsDraw(selector, FirstPrimaryWeapon), "A reload query cannot undo the draw");
            check(!RifleReloadCheck.AllowsDraw(selector, Scabbard), "Do not go to melee while a valid reload is pending");
        }
        check(plan.Next(reserve, inventory, reader, 11, out bool pack) == spare && !pack, "Ready spare chosen after the draw");
        reserve.Magazine = spare;
        inventory.Reachable.Clear();
        for (int i = 0; i < 60; i++)
            check(!RifleReloadCheck.AllowsDefaultPrimary(selector), "Idle return cannot trade ten rounds for one");
        aks.Magazine.Count = 5;
        check(RifleReloadCheck.AllowsDefaultPrimary(selector), "Replenishing the main weapon releases ownership");
        aks.Magazine.Count = 1;
        spare.Count = 0;
        reserve.Magazine = new Magazine { Well = 2 };
        inventory.Reachable.Add(spare);
        var ammo = new Ammo { StackObjectsCount = 27, IsUsed = true };
        inventory.Reachable.Add(ammo);
        check(!Plan(42), "No supply from spent rounds");
        ammo.IsUsed = false;
        check(Plan(44), "Empty spare plus accessible compatible loose ammunition");
        check(plan.Next(reserve, inventory, reader, 45, out pack) == null && pack, "Request one native magazine fill");
        check(plan.Next(reserve, inventory, reader, 45.25f, out pack) == null && !pack, "Do not loop the packing request");
        spare.Count = 10;
        check(plan.Next(reserve, inventory, reader, 46, out pack) == spare && !pack, "Use only confirmed live rounds");
        check(!Plan(48), "Anti-oscillation backoff");
        check(Plan(75), "Supply can be evaluated again");
        inventory.Reachable.Clear();
        check(plan.Next(reserve, inventory, reader, 76, out pack) == null && plan.Pending == null, "Recheck inventory after a slot change");
        check(!plan.Retain(reserve, aks, 77), "No unusable reserve held after losing the spare");
        inventory.Reachable.Add(spare);
        check(Plan(106), "Reacquired a working spare");
        check(!plan.CanWait(reserve, 112) && !plan.Retain(reserve, aks, 112), "Bound the dry weapon wait");
        plan.Clear();
        check(!plan.CanWait(reserve, 107), "A treatment or new threat can release the gun");
        Console.WriteLine("Last-round reserve, spare selection, resupply and return ownership passed.");
    }
}
