using System.Collections.Generic;
using EFT;
using EFT.InventoryLogic;

namespace SAIN.SAINComponent.Classes.Decision;

internal static class ReloadMagazineGain
{
    // Called only on an accepted native proposal, after any native spare-magazine refill.
    internal static bool KeepCurrent(
        Weapon weapon,
        InventoryController inventory,
        ref Magazine candidate,
        ref List<Ammo> loose,
        List<Magazine> spareBuffer,
        List<Ammo> ammoBuffer,
        out int loaded,
        out int replacement
    )
    {
        loaded = replacement = 0;
        if (
            candidate == null
            || loose?.Count > 0
            || weapon.MalfState.State != Weapon.EMalfunctionState.None
            || weapon.ReloadMode
                is not (Weapon.EReloadMode.ExternalMagazine or Weapon.EReloadMode.ExternalMagazineWithInternalReloadSupport)
            || weapon.GetCurrentMagazine() is not { } current
        )
        {
            return false;
        }

        loaded = Feedable(weapon, current);
        if (loaded == 0)
        {
            return false;
        }

        replacement = Feedable(weapon, candidate);
        if (replacement > loaded)
        {
            return false;
        }

        // EFT ranks spares by total rounds. A mixed mag can hide a shorter spare that actually feeds longer.
        if (replacement < candidate.Count && BetterMixedAlternative(weapon, inventory, current, loaded, spareBuffer) is { } better)
        {
            candidate = better;
            return false;
        }

        // EFT prefers a detachable mag on a hybrid. Keeping it still permits the
        // same loose-round path EFT uses when no spare mag was found.
        if (
            weapon.ReloadMode == Weapon.EReloadMode.ExternalMagazineWithInternalReloadSupport
            && current.Count < current.MaxCount
            && weapon.Chambers.Length > 0
        )
        {
            try
            {
                inventory.GetAcceptableItemsNonAlloc(
                    BotReload._availableEquipmentSlots,
                    ammoBuffer,
                    a => a.StackObjectsCount > 0 && weapon.Chambers[0].CanAccept(a) && a.CheckAction(null).Succeeded
                );
                if (ammoBuffer.Count > 0)
                {
                    loose = new List<Ammo>(ammoBuffer); // EFT owns the list through animation completion.
                    candidate = null!;
                    return false;
                }
            }
            finally
            {
                ammoBuffer.Clear();
            }
        }

        candidate = null!;
        return true;
    }

    private static Magazine? BetterMixedAlternative(
        Weapon weapon,
        InventoryController inventory,
        Magazine current,
        int loaded,
        List<Magazine> buffer
    )
    {
        try
        {
            if (weapon.GetMagazineSlot() is not { } slot || !ReadMagazines(inventory, buffer))
            {
                return null;
            }

            Magazine? best = null;
            foreach (var mag in buffer)
            {
                if (ReferenceEquals(mag, current) || mag.Count <= loaded)
                {
                    continue;
                }

                int feed = Feedable(weapon, mag);
                if (feed <= loaded || !ItemManipulator.CheckMoveIgnoringTargetItem(mag, slot, inventory).Succeeded)
                {
                    continue;
                }

                best = mag;
                loaded = feed;
            }

            return best;
        }
        finally
        {
            buffer.Clear();
        }
    }

    // EFT's loose ammo reload starts nothing and calls nothing back unless the chamber is empty or the loaded magazine has room
    internal static bool HasRoomForLooseAmmo(Weapon weapon)
    {
        return weapon != null && (weapon.ChamberAmmoCount == 0 || weapon.GetCurrentMagazine() is { } mag && mag.MaxCount > mag.Count);
    }

    internal static int Loaded(Weapon weapon)
    {
        int rounds = weapon.GetCurrentMagazine() is { } mag ? Feedable(weapon, mag) : 0;
        foreach (var chamber in weapon.Chambers)
        {
            if (chamber.ContainedItem is Ammo { IsUsed: false } round && chamber.CanAccept(round))
            {
                rounds++;
            }
        }

        return rounds;
    }

    internal static bool NonfeedingMagazine(Weapon weapon)
    {
        return weapon?.GetCurrentMagazine() is { Count: > 0 } mag && !mag.IsAmmoCompatible(weapon.Chambers);
    }

    internal static int Feedable(Weapon weapon, Magazine magazine)
    {
        if (magazine.Count == 0 || !magazine.IsAmmoCompatible(weapon.Chambers))
        {
            return 0;
        }

        var stacks = magazine.Cartridges._items;
        if (stacks.Count <= 1 || weapon.Chambers.Length == 0)
        {
            return magazine.Count;
        }

        // EFT feeds from Last. Count only the consecutive compatible stacks before a bad cartridge.
        int count = stacks[stacks.Count - 1].StackObjectsCount;
        for (int i = stacks.Count - 2; i >= 0; i--)
        {
            bool accepted = false;
            foreach (var chamber in weapon.Chambers)
            {
                if (chamber.CanAccept(stacks[i]))
                {
                    accepted = true;
                    break;
                }
            }

            if (!accepted)
            {
                break;
            }

            count += stacks[i].StackObjectsCount;
        }

        return count;
    }

    internal const int Limit = 128;

    internal static bool ReadMagazines(InventoryController controller, IList<Magazine> items)
    {
        controller.GetReachableItemsOfTypeNonAlloc(items);
        return AppendBeltMagazines(controller, items);
    }

    internal static ContainerCollection? WornBelt(InventoryController controller)
    {
        return controller.Inventory.Equipment.GetSlot(EquipmentSlot.ArmBand)?.ContainedItem as ContainerCollection;
    }

    internal static bool AppendBeltMagazines(InventoryController controller, IList<Magazine> items)
    {
        if (items.Count > Limit)
        {
            return false;
        }

        var belt = WornBelt(controller);
        if (belt == null)
        {
            return true;
        }

        int visited = 0;
        // Direct contents only, just like the native pocket/vest query. No nested
        // container, backpack, secure container or loose weapon is made reachable.
        foreach (var container in belt.Containers)
        {
            foreach (var item in container.Items)
            {
                if (++visited > Limit)
                {
                    return false;
                }

                if (item is not Magazine magazine || items.Contains(magazine))
                {
                    continue;
                }

                if (items.Count >= Limit)
                {
                    return false;
                }

                items.Add(magazine);
            }
        }

        return true;
    }
}
