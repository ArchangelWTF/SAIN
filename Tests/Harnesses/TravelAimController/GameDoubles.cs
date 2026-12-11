using SAIN.Preset.Shared.Enums;
using SAIN.Preset.Shared.GlobalSettings.Categories;
using SAIN.Models.Enums;

namespace UnityEngine
{
    public static class Time { public static float time; }
    public struct Vector3
    {
        public float x, y, z;
        public readonly float magnitude => MathF.Sqrt(x*x + y*y + z*z);
    }
}
namespace EFT
{
    public class Player
    {
        public class FirearmController { }
        public object HandsController = new FirearmController();
        public bool IsInPronePose, IsSprintEnabled;
        public UnityEngine.Vector3 Velocity = new() { x = 1 };
    }
    public class BotAimingData { public bool HardAim; }
}
namespace SAIN.Layers.Combat.Solo { public class AvoidGrenadeAction { } public class RushEnemyAction { } }
namespace SAIN.Layers.Combat.Solo.Cover { public class SeekCoverAction { } }
namespace SAIN.Models.Enums
{
    public enum EBotMoveStatus { Moving, DoorInteraction }
    public enum EShootReason { None, Suppress }
    public enum AimStatus { NoTarget, Aiming }
}
namespace SAIN.SAINComponent.Classes.WeaponFunction
{
    public class ShootController
    {
        public bool IsAiming { get; private set; }
        public List<bool> Commands { get; } = new();
        public void SetAim(bool value) { Commands.Add(value); IsAiming = value; }
    }
    public class Weapons { public bool HaveBullets = true; public ShootController ShootController = new(); }
    public class AimingManager { public object CurrentAiming = new EFT.BotAimingData(); }
    public class ShootData { public bool Shooting; }
    public class Owner
    {
        public AimingManager AimingManager = new();
        public Weapons WeaponManager = new();
        public ShootData ShootData = new();
    }
    public class NativePath { public bool Moving = true, Crawling; public EBotMoveStatus Status; }
    public class Mover { public NativePath ActivePath = new(); public bool Running; }
    public class KnownPlaces { public UnityEngine.Vector3? LastKnownPosition; }
    public class Enemy { public string EnemyProfileId = "target"; public KnownPlaces KnownPlaces = new(); }
    public class Decision { public ECombatDecision CurrentCombatDecision = ECombatDecision.SeekCover; }
    public class Cover { public object CoverInUse; }
    public class Door { public bool Active; }
    public class Aim { public AimStatus AimStatus; }
    public class ManualShoot { public bool Shooting; public EShootReason Reason; }
    public class Bot
    {
        internal DiagnosticJournalStub DiagnosticJournal => null;
        internal string ProfileId => "observer";
        public bool SAINLayersActive = true, BotActive = true, IsDead, GameEnding, Authority = true;
        public object CurrentAction = new Layers.Combat.Solo.Cover.SeekCoverAction();
        public Mover Mover = new();
        public Decision Decision = new();
        public Cover Cover = new();
        public Door DoorTactic = new();
        public ManualShoot ManualShoot = new();
        public Aim Aim = new();
        public Enemy GoalEnemy = new();
        public EFT.Player Player = new();
    }
    public static class TacticalRoleScope { public static bool Supports(Bot bot) => true; }
    public static class TacticalIntegration { public static bool Allows(Bot bot) => bot.Authority; }
    public class General { public TacticalTravelAimSettings TravelAim = new(); }
    public class Global { public General General = new(); }
    public class Preset { public Global GlobalSettings = new(); }
    public static class SAINPlugin { public static Preset LoadedPreset = new(); }
    public class BaseController { public virtual void ManualUpdate() { } }
    public partial class AimDownSightsController : BaseController
    {
        private const float ADS_UPDATE_COOLDOWN = .2f;
        private float _timeLastADSUpdate;
        public bool AimingDownSights { get; private set; }
        public Bot Bot { get; } = new();
        public Owner BotOwner { get; } = new();
        public bool NativeWish = true;
        public int NativeQueries;
        public bool ShallAimDownSights(UnityEngine.Vector3? position, Enemy enemy) { NativeQueries++; return NativeWish; }
    }
}
