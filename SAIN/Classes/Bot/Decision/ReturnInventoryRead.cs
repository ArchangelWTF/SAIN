using System;
using System.Collections.Generic;
using EFT;
using EFT.InventoryLogic;

namespace SAIN.SAINComponent.Classes.Decision;

internal sealed class ReturnInventoryRead : IDisposable
{
    private readonly List<Magazine> magazines = new();
    private readonly List<Ammo> ammo = new();
    private bool reading;
    private bool readMagazines;
    private bool readAmmo;

    internal ReturnInventoryRead Begin()
    {
        // A Harmony hook can re-enter weapon selection while EFT is enumerating.
        var scope = reading ? new ReturnInventoryRead() : this;
        scope.reading = true;
        return scope;
    }

    internal List<Magazine> Magazines(InventoryController inventory)
    {
        if (!readMagazines)
        {
            inventory.GetReachableItemsOfTypeNonAlloc(magazines);
            readMagazines = true;
        }
        return magazines;
    }

    internal List<Ammo> AmmoStacks(InventoryController inventory)
    {
        if (!readAmmo)
        {
            inventory.GetAcceptableItemsNonAlloc(BotReload._availableEquipmentSlots, ammo);
            readAmmo = true;
        }
        return ammo;
    }

    public void Dispose()
    {
        magazines.Clear();
        ammo.Clear();
        reading = readMagazines = readAmmo = false;
    }
}
