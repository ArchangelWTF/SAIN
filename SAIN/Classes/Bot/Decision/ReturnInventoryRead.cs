using System;
using System.Collections.Generic;
using EFT;
using EFT.InventoryLogic;

namespace SAIN.SAINComponent.Classes.Decision;

internal sealed class ReturnInventoryRead : IDisposable
{
    private readonly List<Magazine> _magazines = new();
    private readonly List<Ammo> _ammo = new();
    private bool _reading;
    private bool _readMagazines;
    private bool _readAmmo;

    internal ReturnInventoryRead Begin()
    {
        // A Harmony hook can re-enter weapon selection while EFT is enumerating.
        var scope = _reading ? new ReturnInventoryRead() : this;
        scope._reading = true;
        return scope;
    }

    internal List<Magazine> Magazines(InventoryController inventory)
    {
        if (!_readMagazines)
        {
            inventory.GetReachableItemsOfTypeNonAlloc(_magazines);
            _readMagazines = true;
        }

        return _magazines;
    }

    internal List<Ammo> AmmoStacks(InventoryController inventory)
    {
        if (!_readAmmo)
        {
            inventory.GetAcceptableItemsNonAlloc(BotReload._availableEquipmentSlots, _ammo);
            _readAmmo = true;
        }

        return _ammo;
    }

    public void Dispose()
    {
        _magazines.Clear();
        _ammo.Clear();
        _reading = _readMagazines = _readAmmo = false;
    }
}
