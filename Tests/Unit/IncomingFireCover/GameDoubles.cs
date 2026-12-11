using EFT;
using EFT.Ballistics;
using SAIN.Models.Structs;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.SubComponents.CoverFinder;
using UnityEngine;

namespace UnityEngine
{
    public readonly record struct Vector3(float x, float y, float z)
    {
        public float sqrMagnitude => x * x + y * y + z * z;
        public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.x - b.x, a.y - b.y, a.z - b.z);
        public static Vector3 operator *(Vector3 a, float b) => new(a.x * b, a.y * b, a.z * b);
    }
    public static class Mathf
    {
        public const float Deg2Rad = MathF.PI / 180f;
        public static float Sin(float v) => MathF.Sin(v);
        public static float Cos(float v) => MathF.Cos(v);
    }
    public static class Time { public static float time = 20; }
}

namespace EFT
{
    public enum EDamageType { Bullet, Explosion }
    public enum WildSpawnType { pmcUSEC, pmcBEAR, assault }
    public interface IMedsController { }
    public class ActorHands
    {
        public bool ThrowDuringCheck;
        public bool IsInInteractionStrictCheck() => ThrowDuringCheck
            ? throw new InvalidOperationException("test hands provider") : false;
    }
    public class IPlayer
    {
        public string ProfileId;
        public bool IsAI = true;
        public Health HealthController = new();
        public Vector3 Position;
        public AI AIData;
        public ActorHands HandsController = new();
    }
    public sealed class Health { public bool IsAlive = true; }
    public sealed class AI { public Owner BotOwner = new(); }
    public sealed class Owner
    {
        public Group BotsGroup = new();
        public Weapon WeaponManager = new();
        public Medical Medecine = new();
        public Door DoorOpener = new();
    }
    public sealed class Group
    {
        public bool Ally, ContainsOwner;
        public bool IsAlly(IPlayer actor) => Ally;
        public bool Contains(Owner owner) => ContainsOwner;
    }
    public sealed class Weapon
    {
        public bool HaveBullets = true;
        public ReloadState Reload = new();
        public Selection Selector = new();
        public GrenadeAction Grenades = new();
    }
    public sealed class ReloadState { public bool Reloading; }
    public sealed class Selection { public bool IsChanging; }
    public sealed class GrenadeAction { public bool ThrowindNow; }
    public sealed class Medical { public bool Using; }
    public sealed class Door
    {
        public bool ThrowDuringCheck;
        public bool Interacting => ThrowDuringCheck ? throw new InvalidOperationException("test door provider") : false;
    }
}
namespace EFT.Ballistics
{
    public class Source { public IPlayer iPlayer; }
    public class DamageInfo
    {
        public Source Player;
        public EDamageType DamageType = EDamageType.Bullet;
        public bool DelayedDamage;
        public Vector3 Direction = new(-1f, 0f, 0f);
    }
}
namespace SAIN.Preset.Shared.Enums
{
    public enum ESquadDecision { None, Retreat, BoundingRetreat, Search }
    public enum ECombatDecision { None, SeekCover }
    public enum SAINSoundType { Shot }
}
namespace SAIN.Models.Structs
{
    public struct SAINHearingReport
    {
        public Vector3 position;
        public EEnemyPlaceType placeType;
        public SAINSoundType soundType;
        public bool isDanger, shallReportToSquad;
    }
}
namespace SAIN
{
    public static class Logger
    {
        public static int Warnings;
        public static void LogWarning(string message) => Warnings++;
    }
    public static class SAINPlugin { public static PresetDouble LoadedPreset = new(); }
    public sealed class PresetDouble { public Settings GlobalSettings = new(); }
    public sealed class Settings { public General General = new(); public Mind Mind = new(); }
    public sealed class Mind { public float TacticalContactLifetime = 60f; }
    public sealed class General { public CoverSettings Cover = new(); public bool TacticsForPmcs = true; }
    public sealed class CoverSettings { public bool TakeCoverOnDistantHit = true; public float DistantHitMinimumDistance = 80f; }
}
namespace SAIN.SAINComponent.SubComponents.CoverFinder
{
    public class CoverPoint { public bool BotInThisCover, Spotted; public CoverData CoverData = new(); }
    public class CoverData { public bool IsBad; }
}
namespace SAIN.SAINComponent.Classes.EnemyClasses
{
    public enum EEnemyPlaceType { Injury }
    public class KnownPlaces
    {
        public object LastSeenPlace;
        public Vector3? Position;
        public void UpdatePersonalHeardPosition(SAINHearingReport report, float time) => Position = report.position;
    }
    public class Enemy
    {
        public IPlayer EnemyPlayer;
        public string EnemyProfileId => EnemyPlayer.ProfileId;
        public bool IsVisible, IsZombie;
        public KnownPlaces KnownPlaces = new();
        public Vector3? LastKnownPosition => KnownPlaces.Position;
        public float TimeSinceLastKnownUpdated;
    }
}
namespace SAIN.SAINComponent.Classes
{
    internal static class TacticalRoleScope
    {
        public static bool HumanOpponentsOnly;
        public static bool AllowsOpponent(BotDouble bot, IPlayer shooter) => !HumanOpponentsOnly || shooter?.IsAI == false;
    }
    public class BotDouble
    {
        internal DiagnosticJournalStub DiagnosticJournal => null;
        public IPlayer Player = new() { ProfileId = "subject" };
        public Vector3 Position => Player.Position;
        public string ProfileId => Player.ProfileId;
        public Owner BotOwner = new();
        public Info Info = new();
        public Squad Squad = new();
        public Contacts EnemyController = new();
        public BotCover Cover = new();
        public Grenades Grenade = new();
    }
    public class Info { public BotProfile Profile = new(); }
    public class BotProfile { public WildSpawnType WildSpawnType = WildSpawnType.pmcUSEC; }
    public class Squad { public Dictionary<string, object> Members = []; }
    public class Contacts
    {
        public List<Enemy> VisibleEnemies = [];
        public Enemy Enemy;
        public Enemy CheckAddEnemy(IPlayer player) => Enemy?.EnemyPlayer == player ? Enemy : null;
    }
    public class BotCover
    {
        public CoverPoint CoverInUse, CoverPoint_MovingTo;
        public List<CoverPoint> CoverPoints = [];
    }
    public class Grenades { public object GrenadeDangerPoint; }
    public static class TacticalIntegration { public static bool Allows(BotDouble bot) => true; }
    public class BotBase(BotDouble bot)
    {
        protected BotDouble Bot = bot;
        protected Owner BotOwner => Bot.BotOwner;
        protected IPlayer Player => Bot.Player;
        public virtual void ManualUpdate() { }
    }
    public partial class BotHitByEnemyClass(BotDouble bot) : BotBase(bot)
    {
        public bool Receive(DamageInfo info) => TryRememberDistantHit(info);
    }
}
