using EFT;
using EFT.Ballistics;
using SAIN.Components;
using SAIN.Models.Structs;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

public enum EBodyPart { Arm }

namespace UnityEngine
{
    public readonly record struct Vector3(float X, float Y, float Z) { public float x => X; public float y => Y; public float z => Z; }
    public static class Time { public static float time => 10f; }
}

namespace EFT
{
    public enum EBotEnemyCause { checkAddTODO }
    public sealed class Health { public bool IsAlive = true; }
    public sealed class Player
    {
        public string ProfileId => "source";
        public Health HealthController { get; } = new();
        public Vector3 Position = new(70, 0, 3);
    }

    public sealed class BotGroup
    {
        public Dictionary<Player, object> Enemies { get; } = [];
        public int Adds;
        public bool Ally;
        public bool Hostile = true;
        public bool IsAlly(Player player) => Ally;
        public bool IsPlayerEnemy(Player player) => Hostile;
        public void RegisterExisting(Player player) => Enemies.Add(player, new());
        public void AddEnemy(Player player, EBotEnemyCause cause)
        {
            Adds++;
            RegisterExisting(player);
        }
    }

    public sealed class BotOwner { public BotGroup BotsGroup = new(); }
}

namespace EFT.Ballistics
{
    public sealed class DamageSource { public Player iPlayer; }
    public sealed class TestWeapon { public string Id; }
    public sealed class DamageInfo { public DamageSource Player; public int DamageType; public TestWeapon Weapon; public float Damage; }
}

namespace SAIN.Preset
{
    public sealed class BotType { public List<string> BrainsToApply; public string BaseBrain; }
    public static class BotTypeDefinitions { public static Dictionary<int, BotType> BotTypes { get; } = []; }
}

namespace SAIN.Preset.Shared.Enums
{
    public enum SAINSoundType { None, Shot }
}

namespace SAIN.Models.Structs
{
    public struct SAINHearingReport
    {
        public Vector3 position;
        public SAINSoundType soundType;
        public EEnemyPlaceType placeType;
        public bool isDanger;
        public bool shallReportToSquad;
    }
}

namespace SAIN
{
    internal static class Logger
    {
        public static void LogWarning(object message) { }
    }
    public sealed class Mind { public bool CustomRoleInjuryReports = true; }
    public sealed class Settings { public Mind Mind { get; } = new(); }
    public sealed class PresetDouble { public Settings GlobalSettings { get; } = new(); }
    public static class SAINPlugin { public static PresetDouble LoadedPreset { get; } = new(); }
}

namespace SAIN.SAINComponent.Classes.EnemyClasses
{
    public enum EEnemyPlaceType { Hearing, Injury }
    public sealed class KnownPlaces
    {
        public List<SAINHearingReport> Reports { get; } = [];
        public bool ObserverThrows;
        public void UpdatePersonalHeardPosition(SAINHearingReport report, float time)
        {
            if (ObserverThrows) throw new InvalidOperationException("Simulated third-party subscriber");
            Reports.Add(report);
        }
    }
    public sealed class EnemyStatus
    {
        public int Hits;
        public void GetHit(DamageInfo damage) => Hits++;
    }
    public sealed class Enemy
    {
        public KnownPlaces KnownPlaces { get; } = new();
        public EnemyStatus Status { get; } = new();
    }
}

namespace SAIN.Components
{
    public sealed class ProfileDouble { public int WildSpawnType => 777; }
    public sealed class InfoDouble { public ProfileDouble Profile { get; } = new(); }
    public sealed class EnemyEvents { public Action<string, Enemy> OnEnemyRemoved; }
    public sealed class EnemyController(BotOwner owner)
    {
        public EnemyEvents Events { get; } = new();
        private readonly Dictionary<string, Enemy> _contacts = [];
        public bool NoEnemyInfo;
        public Enemy GetEnemy(string id, bool mustBeActive) => _contacts.GetValueOrDefault(id);
        public Enemy CheckAddEnemy(Player player)
        {
            if (NoEnemyInfo || owner.BotsGroup?.Enemies.ContainsKey(player) != true) return null;
            if (!_contacts.TryGetValue(player.ProfileId, out var contact))
                _contacts[player.ProfileId] = contact = new Enemy();
            return contact;
        }
    }
    public sealed class Memory
    {
        public int Reports;
        public Vector3 Position;
        public Enemy Enemy;
        public void SetUnderFire(Enemy enemy, Vector3 position)
        {
            Reports++;
            Enemy = enemy;
            Position = position;
        }
    }
    internal sealed class GameWorldComponent
    {
        internal static GameWorldComponent Instance { get; } = new();
        internal HitJournal TacticalJournal { get; } = new();
    }
    internal sealed class HitJournal
    {
        internal bool Recording { get; set; }
        internal bool WritesDebug => Recording;
        internal void Detail(BotComponent bot, string feature, string stage, object data, string target) { }
        internal int Hits { get; private set; }
        internal void Record(BotComponent bot,string kind,string stage,string part,float damage,string source,object data = null)
        {
            if (kind=="combat" && stage=="hit") Hits++;
        }
    }
    public sealed class BotComponent
    {
        public BotComponent() => EnemyController = new EnemyController(BotOwner);
        public BotOwner BotOwner { get; } = new();
        public InfoDouble Info { get; } = new();
        public EnemyController EnemyController { get; }
        public Memory Memory { get; } = new();
        public bool HandledDistantHit;
        public bool AllowImpact = true;
    }
}

namespace SAIN.SAINComponent
{
    public abstract class BotBase(BotComponent bot)
    {
        public BotComponent Bot { get; } = bot;
        public BotOwner BotOwner => Bot.BotOwner;
        public virtual void Init() { }
        public virtual void Dispose() { }
    }
}

namespace SAIN.SAINComponent.Classes
{
    public static class TacticalRoleScope
    {
        public static bool AllowsCustomRole(BotComponent bot, EFT.Player opponent) => true;
    }

    public static class TacticalIntegration
    {
        public static bool Allows(BotComponent bot) => bot.AllowImpact;
    }
    internal sealed class IncomingFireDouble { public void Forget(string id) { } }
    public partial class BotHitByEnemyClass
    {
        private readonly IncomingFireDouble _incomingFire = new();
        private bool TryRememberDistantHit(DamageInfo damage) => Bot.HandledDistantHit;
    }
}
