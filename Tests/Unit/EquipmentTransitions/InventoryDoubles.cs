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
    internal enum EquipmentSlot { ArmBand, TacticalVest }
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
        internal bool CanAccept(Item item) => MagazineSlot ? item is Magazine { FitsSlot:true } : item is Ammo ammo && ammo.Caliber == RequiredCaliber;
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
        internal EReloadMode ReloadMode;
        internal Magazine Magazine;
        internal Malfunction MalfState = new();
        internal Slot[] Chambers = [new()];
        internal Magazine GetCurrentMagazine() => Magazine;
        internal Slot GetMagazineSlot() => new() { MagazineSlot=true };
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
        private readonly Slot belt = new();
        internal Slot GetSlot(EquipmentSlot slot) => belt;
    }
    internal static class ItemManipulator
    {
        internal static Result CheckMoveIgnoringTargetItem(Item item, Slot slot, InventoryController inventory) =>
            new(item is Magazine && slot != null);
    }
}
