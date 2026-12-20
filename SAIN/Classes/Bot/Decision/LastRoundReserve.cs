using System.Text;
using EFT.InventoryLogic;

namespace SAIN.SAINComponent.Classes.Decision;

// Only consider magazines that EFT can move from a reachable slot. A loose stack
// by itself cannot reload a rifle that takes detachable magazines.
internal sealed class LastRoundReserve
{
    private Weapon _source;
    private Weapon _target;
    private float _deadline;
    private float _nextProbe;
    private bool _packed;

    internal Weapon Pending { get; private set; }

    // A close sound or squad report can matter even before first sight.
    internal static bool Quiet(float sincePressure, float sinceSeen, float sinceContact, float knownDistance) =>
        sincePressure > 5f && sinceSeen > 5f && (sinceContact > 5f || knownDistance > 30f);

    internal void Finish() => Pending = null;

    // Called only on a recorded low-ammo shot. Preserve empty and incompatible
    // feeds in the evidence instead of reporting only the selected replacement.
    internal static string DescribeSpares(Weapon gun, InventoryController inventory, ReturnInventoryRead reader)
    {
        if (gun.GetMagazineSlot() is not { } slot || gun.Chambers.Length == 0)
            return "n/a";

        using var items = reader.Begin();
        var result = new StringBuilder();
        foreach (var mag in items.Magazines(inventory))
        {
            if (mag == gun.GetCurrentMagazine() || !slot.CanAccept(mag))
                continue;
            if (result.Length > 0) result.Append(',');
            result.Append(ReloadMagazineGain.Feedable(gun, mag)).Append('/').Append(mag.Count);
            if (!ItemManipulator.CheckMoveIgnoringTargetItem(mag, slot, inventory).Succeeded)
                result.Append("(busy)");
        }

        return result.Length == 0 ? "none" : result.ToString();
    }

    internal void Clear()
    {
        _source = _target = Pending = null;
    }

    internal bool Retain(Weapon current, Weapon main, float now)
    {
        return current != null && current == _target && main == _source
            && ReloadMagazineGain.Loaded(main) <= 1
            && (Pending == current && now < _deadline
                || current.MalfState.State == Weapon.EMalfunctionState.None
                    && current.Repairable.Durability > 0 && ReloadMagazineGain.Loaded(current) > 1);
    }

    internal bool Plan(Weapon held, Weapon other, InventoryController inventory, ReturnInventoryRead reader, float now)
    {
        if (now < _nextProbe || inventory == null || held.ReloadMode != Weapon.EReloadMode.ExternalMagazine
            || other.ReloadMode != Weapon.EReloadMode.ExternalMagazine)
            return false;

        _nextProbe = now + 2f;
        using var items = reader.Begin();
        int remaining = ReloadMagazineGain.Loaded(held);
        if (remaining > 1 || Spare(held, inventory, items, remaining, out _) != null)
            return false;

        int alternate = ReloadMagazineGain.Loaded(other);
        if (alternate <= remaining && (alternate != 0 || Spare(other, inventory, items, remaining, out _) == null))
            return false;

        _source = held;
        _target = other;
        Pending = alternate == 0 ? other : null;
        _packed = false;
        _deadline = now + 6f;
        // A refused draw or a failed reload must not start another slot loop.
        _nextProbe = now + 30f;
        return true;
    }

    internal bool CanWait(Weapon held, float now)
    {
        return Pending != null && held == Pending && now < _deadline && ReloadMagazineGain.Loaded(held) == 0;
    }

    internal Magazine Next(Weapon held, InventoryController inventory, ReturnInventoryRead reader, float now, out bool pack)
    {
        pack = false;
        if (!CanWait(held, now) || inventory == null)
        {
            Pending = null;
            return null;
        }

        using var items = reader.Begin();
        var mag = Spare(held, inventory, items, ReloadMagazineGain.Loaded(_source), out bool needsPacking);
        if (needsPacking)
        {
            pack = !_packed;
            _packed = true;
            return null;
        }

        Pending = null;
        return mag;
    }

    private static Magazine Spare(Weapon gun, InventoryController inventory, ReturnInventoryRead items, int minimum, out bool needsPacking)
    {
        needsPacking = false;
        if (gun.GetMagazineSlot() is not { } slot || gun.Chambers.Length == 0)
            return null;

        var mags = items.Magazines(inventory);
        Magazine best = null;
        Magazine empty = null;
        foreach (var mag in mags)
        {
            if (mag == gun.GetCurrentMagazine() || !slot.CanAccept(mag)
                || !ItemManipulator.CheckMoveIgnoringTargetItem(mag, slot, inventory).Succeeded)
                continue;

            int feed = ReloadMagazineGain.Feedable(gun, mag);
            if (feed > minimum)
            {
                best = mag;
                minimum = feed;
            }
            else if (best == null && empty == null && mag.Count == 0 && mag.MaxCount > minimum)
            {
                foreach (var stack in items.AmmoStacks(inventory))
                {
                    if (!stack.IsUsed && stack.StackObjectsCount > minimum && gun.Chambers[0].CanAccept(stack)
                        && mag.CheckCompatibility(stack) && stack.CheckAction(null).Succeeded)
                    {
                        empty = mag;
                        break;
                    }
                }
            }
        }

        needsPacking = best == null && empty != null;
        return best ?? empty;
    }
}
