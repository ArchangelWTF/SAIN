namespace EFT
{
    using InventoryLogic;
    internal static class BotReload
    {
        internal static readonly EquipmentSlot[] _availableEquipmentSlots = [EquipmentSlot.TacticalVest];
    }
}

namespace EFT.InventoryLogic
{
    internal enum EquipmentSlot { ArmBand, TacticalVest, FirstPrimaryWeapon, SecondPrimaryWeapon, Holster, Scabbard }
    internal class Item
    {
        internal int StackObjectsCount = 1;
    }
    internal class Ammo : Item
    {
        internal string Caliber = "Caliber556x45NATO";
        internal bool IsUsed;
        internal Result CheckAction(object action) => new(true);
    }
    internal readonly record struct Result(bool Succeeded);
    internal class Slot
    {
        internal Item ContainedItem;
        internal string RequiredCaliber = "Caliber556x45NATO";
        internal bool MagazineSlot;
        internal int Well;
        internal bool CanAccept(Item item) => MagazineSlot ? item is Magazine { FitsSlot:true } mag && mag.Well == Well : item is Ammo ammo && ammo.Caliber == RequiredCaliber;
    }
    internal class ContainerCollection : Item
    {
        internal List<Container> Containers = new();
    }
    internal class Container
    {
        internal List<Item> Items = new();
    }
    internal class CartridgeStack
    {
        internal List<Ammo> _items = new();
    }
    internal class Magazine : Item
    {
        internal int Well;
        internal bool Movable = true;
        internal int Count, MaxCount = 30;
        internal bool AmmoCompatible = true;
        internal bool FitsSlot = true;
        internal bool CheckCompatibility(Ammo ammo) => ammo.Caliber == "Caliber556x45NATO";
        internal readonly CartridgeStack Cartridges = new();
        internal bool IsAmmoCompatible(Slot[] chambers) => AmmoCompatible;
    }
    internal class Weapon : Item
    {
        internal enum EReloadMode { ExternalMagazine, ExternalMagazineWithInternalReloadSupport, InternalMagazine, OnlyBarrel }
        internal enum EMalfunctionState { None, Misfire }
        internal sealed class Malfunction { internal EMalfunctionState State; }
        internal sealed class Condition { internal float Durability = 100; }
        internal Condition Repairable = new();
        internal EReloadMode ReloadMode;
        internal bool BoltAction;
        internal string WeapClass;
        internal Magazine Magazine;
        internal Malfunction MalfState = new();
        internal Slot[] Chambers = [new()];
        internal int ChamberAmmoCount
        {
            get
            {
                int count = 0;
                foreach (var chamber in Chambers)
                {
                    if (chamber.ContainedItem != null) count++;
                }
                return count;
            }
        }
        internal Magazine GetCurrentMagazine() => Magazine;
        internal int Well;
        internal Slot GetMagazineSlot() => new() { MagazineSlot=true, Well=Well };
    }
    internal class InventoryController
    {
        internal List<Item> Reachable = new();
        internal Inventory Inventory = new();
        internal void GetReachableItemsOfTypeNonAlloc<T>(IList<T> items) where T : Item
        {
            foreach (var item in Reachable.OfType<T>()) items.Add(item);
        }
        internal void GetAcceptableItemsNonAlloc<T>(EquipmentSlot[] slots, IList<T> items, Predicate<T> accept = null) where T : Item
        {
            foreach (var item in Reachable.OfType<T>().Where(item => accept == null || accept(item))) items.Add(item);
        }
    }
    internal class Inventory
    {
        internal Equipment Equipment = new();
    }
    internal class Equipment
    {
        private readonly Dictionary<EquipmentSlot, Slot> slots = new();
        internal Slot GetSlot(EquipmentSlot slot)
        {
            if (!slots.TryGetValue(slot, out var item)) slots.Add(slot, item = new());
            return item;
        }
    }
    internal static class ItemManipulator
    {
        internal static Result CheckMoveIgnoringTargetItem(Item item, Slot slot, InventoryController inventory) =>
            new(item is Magazine { Movable: true } && slot != null);
    }
}
