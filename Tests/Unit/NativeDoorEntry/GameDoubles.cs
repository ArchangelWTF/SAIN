namespace EFT
{
    public enum EPlayerState { Idle, BreachDoor, Approach, DoorInteraction, Open }
    public interface IGrenadeController { }
    public class Hands { public object Item = new InventoryLogic.Weapon(); }
    public sealed class GrenadeHands : Hands, IGrenadeController { }
    public class MovementState { public EPlayerState Name; }
    public class MovementContext { public MovementState CurrentState = new(); }
    public class Player
    {
        public MovementContext MovementContext = new();
        public Hands HandsController = new();
        public AIData AIData;
    }
    public class AIData { public Owner BotOwner = new(); }
    public class Group
    {
        public Owner Member;
        public bool Contains(Owner other) => other == Member;
    }
    public class Owner
    {
        public NativeDoor DoorOpener = new();
        public WeaponManager WeaponManager = new();
        public Group BotsGroup = new();
    }
    public class NativeDoor { public bool Interacting; }
    public class WeaponManager { public bool HaveBullets = true; }
    public class Enemy
    {
        public string EnemyProfileId = "hostile";
        public Player EnemyPlayer = new();
    }
}
namespace EFT.InventoryLogic { public class Weapon { } }
namespace SAIN
{
    public static class SAINPlugin { public static Preset LoadedPreset = new(); }
    public class Preset { public Settings GlobalSettings = new(); }
    public class Settings { public General General = new(); }
    public class General { public DoorSettings Doors = new(); }
    public class DoorSettings { public bool NativeDoorEntry = true; }
}
namespace SAIN.SAINComponent.Classes.Mover
{
    using EFT;
    public class Squad { public Dictionary<string, object> Members = new(); }
    public class BotModel
    {
        public string ProfileId = "bot";
        public bool SAINLayersActive = true, Supported = true, Authority = true;
        public Squad Squad = new();
        public Enemy GoalEnemy = new();
    }
    public partial class DoorOpener
    {
        private void ForgetTransit() { }
        private void ResetDoorMaintenance() { }
        public Player Player = new();
        public Owner BotOwner = new();
        public BotModel Bot = new();
    }
    public static class TacticalRoleScope { public static bool Supports(BotModel bot) => bot.Supported; }
    public static class TacticalIntegration { public static bool Allows(BotModel bot) => bot.Authority; }
}
