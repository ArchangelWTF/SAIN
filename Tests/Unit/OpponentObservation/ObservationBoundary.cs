using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.GlobalSettings;

namespace UnityEngine
{
    public static class Time { public static float time; public static int frameCount; }
}
namespace EFT.InventoryLogic
{
    public enum EquipmentSlot { TacticalVest, ArmorVest, Headwear }
    public class ArmorComponent { }
    public class Item
    {
        public ArmorComponent Armor;
        public T GetItemComponent<T>() where T : class => Armor as T;
    }
    public class Weapon : Item { public string WeapClass; }
    public class Slot { public Item ContainedItem; }
    public class Equipment
    {
        public Dictionary<EquipmentSlot, Slot> Slots = new();
        public Slot GetSlot(EquipmentSlot slot) => Slots.GetValueOrDefault(slot);
    }
}
namespace EFT
{
    using EFT.InventoryLogic;
    public enum EBodyPart { LeftArm, RightArm, Chest, Head }
    public class Player
    {
        public bool IsAI;
        public Hands HandsController = new();
        public Inventory Inventory = new();
    }
    public class Hands { public Item Item; }
    public class Inventory { public Equipment Equipment = new(); }
}
namespace SAIN
{
    public static class SAINPlugin { public static PresetData LoadedPreset = new(); }
    public class PresetData { public GlobalSettingsClass GlobalSettings = new(); }
}
namespace SAIN.SAINComponent.Classes.EnemyClasses
{
    using EFT;
    public class TestBot { public FlashState Flashed = new(); }
    public class FlashState { public bool IsFlashed; }
    public static class TacticalRoleScope { public static bool Supports(TestBot bot, Player opponent) => true; }
    public static class TacticalIntegration { public static bool Allows(TestBot bot) => true; }
    public class EnemyPlace { }
    public class Places { public bool LatestIsPersonalSight = true; public EnemyPlace LastHeardPlace; }
    public class Part { public bool CanBeSeen = true, LineOfSight = true; public float TimeSeen; }
    public class Body { public Dictionary<EBodyPart, Part> Parts = new(); }
    public class VisionState { public float VisibleStartTime; public Body EnemyParts = new(); }
    public class ObservedEnemy
    {
        public TestBot Bot = new();
        public bool IsVisible = true;
        public float TimeSinceLastKnownUpdated;
        public Player EnemyPlayer = new();
        public VisionState Vision = new();
        public Places KnownPlaces = new();
    }
    public partial class EnemyEvents(ObservedEnemy enemy)
    {
        private readonly ObservedEnemy Enemy = enemy;
        internal void Heard(SAINSoundType type, EnemyPlace place) => RecordHeardInjury(type, place);
    }
}
