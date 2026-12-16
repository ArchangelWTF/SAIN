namespace UnityEngine
{
    public static class Time { public static float time; }
    public record struct Vector3(float x, float y, float z)
    {
        public float sqrMagnitude => x*x+y*y+z*z;
        public static Vector3 operator -(Vector3 a,Vector3 b) => new(a.x-b.x,a.y-b.y,a.z-b.z);
    }
}
namespace EFT.InventoryLogic { public record ThrowWeap(string Id); }
namespace EFT { public record Grenade(string ProfileId,InventoryLogic.ThrowWeap WeaponSource); }
namespace SAIN.Preset.Shared.Enums
{
    public enum ESelfActionType { None, FirstAid }
    public enum ESquadDecision { None, CoverSquadThrow }
}
namespace SAIN.Layers.Combat.Solo { public class FreezeAction {} }
namespace SAIN
{
    public class General { public bool CoordinateSquadThrow=true; }
    public class Settings { public General General=new(); }
    public class ActivePreset { public Settings GlobalSettings=new(); }
    public static class SAINPlugin { public static readonly ActivePreset LoadedPreset=new(); }
    public static class TacticalRoleScope { public static bool Supports(Components.BotComponent bot) => bot.Supported; }
    public static class TacticalIntegration { public static bool Allows(Components.BotComponent bot) => bot.Allowed; }
}
namespace SAIN.Components
{
    using Preset.Shared.Enums;
    public class Status { public bool ShotMeRecently, ShotAtMeRecently; }
    public class Enemy(string id)
    {
        public string EnemyProfileId=id;
        public bool EnemyKnown=true, IsAI, IsVisible, InLineOfSight;
        public Status Status=new();
    }
    public class EnemyController
    {
        public Dictionary<string,Enemy> Enemies=new();
        public IEnumerable<Enemy> KnownEnemies => Enemies.Values;
    }
    public class Squad { public object SquadInfo=new(); public Dictionary<string,BotComponent> Members=new(); }
    public class Decision { public ESelfActionType CurrentSelfDecision; public ESquadDecision CurrentSquadDecision; }
    public class Danger { public UnityEngine.Vector3? GrenadeDangerPoint; }
    public class Door { public bool Active; }
    public class Medical { public bool ProtectPosture; }
    public class Hands { public bool ThrowindNow=true; }
    public class Weapons { public Hands Grenades=new(); }
    public class Owner { public Weapons WeaponManager=new(); }
    public class Activation { public object CurrentAction; }
    public class BotComponent(string id)
    {
        public string ProfileId=id;
        public Enemy GoalEnemy=new("DEV");
        public bool BotActive=true, IsDead, Supported=true, Allowed=true;
        public UnityEngine.Vector3 Position;
        public EnemyController EnemyController=new();
        public Squad Squad=new(); public Decision Decision=new(); public Danger Grenade=new();
        public Door DoorTactic=new(); public Medical Medical=new(); public Owner BotOwner=new();
        public Activation BotActivation=new();
    }
    public record Entry(string Actor,string Stage,string Item,string Target);
    public class Journal
    {
        public List<Entry> Entries=new();
        public void Record(BotComponent bot,string kind,string stage,string item,string target) =>
            Entries.Add(new(bot.ProfileId,stage,item,target));
    }
    public class GameWorldComponent
    {
        public static GameWorldComponent Instance=new();
        public Journal TacticalJournal=new();
    }
}
