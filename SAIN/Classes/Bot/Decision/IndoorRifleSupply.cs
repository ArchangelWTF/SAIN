using EFT.InventoryLogic;

namespace SAIN.SAINComponent.Classes.Decision;

internal static class IndoorRifleSupply
{
    private static bool FitsChamber(Weapon gun, Ammo round)
    {
        foreach (var chamber in gun.Chambers)
        {
            if (chamber.CanAccept(round))
            {
                return true;
            }
        }

        return false;
    }

    internal static bool Enough(
        Weapon rifle,
        InventoryController inventory,
        ReturnInventoryRead resources,
        int minimum = 10,
        bool includePacking = false
    )
    {
        var current = rifle.GetCurrentMagazine();
        int rounds = ReloadMagazineGain.Loaded(rifle);
        if (rounds >= minimum)
        {
            return true;
        }

        if (
            includePacking
            && inventory != null
            && rifle.Chambers.Length > 0
            && rifle.ReloadMode is Weapon.EReloadMode.InternalMagazine or Weapon.EReloadMode.OnlyBarrel
        )
        {
            foreach (var stack in resources.AmmoStacks(inventory))
            {
                if (!stack.IsUsed && FitsChamber(rifle, stack) && (current == null || current.CheckCompatibility(stack)))
                {
                    rounds += stack.StackObjectsCount;
                    if (rounds >= minimum)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        if (inventory == null || rifle.GetMagazineSlot() is not { } slot || rifle.Chambers.Length == 0)
        {
            return false;
        }

        var spares = resources.Magazines(inventory);
        ReloadMagazineGain.AppendBeltMagazines(inventory, spares);
        bool canPack = false;
        foreach (var mag in spares)
        {
            if (ReferenceEquals(mag, current) || !slot.CanAccept(mag))
            {
                continue;
            }

            int feed = ReloadMagazineGain.Feedable(rifle, mag);
            rounds += feed;
            if (rounds >= minimum)
            {
                return true;
            }

            canPack |= feed == mag.Count && mag.Count < mag.MaxCount;
        }

        bool topLoad =
            rifle.ReloadMode == Weapon.EReloadMode.ExternalMagazineWithInternalReloadSupport
            || includePacking
                && current != null
                && current.Count < current.MaxCount
                && ReloadMagazineGain.Feedable(rifle, current) == current.Count;
        if (!canPack && !(topLoad && current != null))
        {
            return false;
        }

        foreach (var stack in resources.AmmoStacks(inventory))
        {
            if (stack.IsUsed || stack.StackObjectsCount <= 0 || !FitsChamber(rifle, stack))
            {
                continue;
            }

            if (!(topLoad && current != null && current.CheckCompatibility(stack)))
            {
                bool fits = false;
                foreach (var mag in spares)
                {
                    if (
                        !ReferenceEquals(mag, current)
                        && mag.Count < mag.MaxCount
                        && slot.CanAccept(mag)
                        && mag.CheckCompatibility(stack)
                        && ReloadMagazineGain.Feedable(rifle, mag) == mag.Count
                    )
                    {
                        fits = true;
                        break;
                    }
                }

                if (!fits)
                {
                    continue;
                }
            }

            rounds += stack.StackObjectsCount;
            if (rounds >= minimum)
            {
                return true;
            }
        }

        return false;
    }
}
