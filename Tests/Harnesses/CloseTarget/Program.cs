using SAIN.Components;
using SAIN.SAINComponent.Classes.Decision;
using SAIN.SAINComponent.Classes.EnemyClasses;

foreach (bool visible in new[] {true,false})
{
    var first = new Enemy { IsVisible = visible };
    first.Path.PathLength = 10;
    var bot = new BotComponent { GoalEnemy = first };
    var known = new EnemyList { first };
    var selection = new DogFightDecisionClass(bot);
    int checks = 0;
    void At(float at, Enemy expected)
    {
        UnityEngine.Time.time = at;
        var selected = selection.CheckShallDogFight(known,out var target);
        if (selected != (expected != null) || target != expected)
            throw new Exception($"Unexpected close target at {at}, visible={visible}");
        checks++;
    }

    At(1,null);
    first.EnemyKnown = true;
    float scan = 1 + (visible ? .1f : .5f);
    At(scan-.001f,null);
    At(scan+.001f,first);
    var alternative = new Enemy { IsVisible=true, EnemyKnown=true };
    known.Add(alternative);
    alternative.Path.PathLength = 6;
    At(2,first); // Exactly 60 percent of the old path.
    alternative.Path.PathLength = 5.99f;
    At(2.249f,first);
    alternative.IsVisible = false;
    At(2.25f,first);
    alternative.IsVisible = true;
    At(2.499f,first);
    At(2.5f,alternative);
    Console.WriteLine($"Native close-target scan: {checks} boundaries passed, visible={visible}");
}

namespace UnityEngine { public static class Time { public static float time; } }
namespace SAIN.Preset.Shared.Enums { public enum ECombatDecision { None, RushEnemy, Retreat, SeekCover } }
namespace SAIN.SAINComponent.Classes.EnemyClasses
{
    public class EnemyList : List<Enemy> { }
    public class Enemy
    {
        public bool EnemyKnown, Seen=true, IsVisible;
        public string EnemyProfileId = Guid.NewGuid().ToString();
        public float TimeSinceSeen;
        public object LastKnownPosition = new();
        public PathInfo Path = new();
        public StatusInfo Status = new();
    }
    public class PathInfo { public float PathLength; }
    public class StatusInfo { public bool ShotMeRecently; }
}
namespace SAIN.Components
{
    public class BotBase(BotComponent bot)
    {
        protected BotComponent Bot => bot;
        protected Owner BotOwner => bot.Owner;
        public virtual void Init() { }
        public virtual void Dispose() { }
    }
    public class BotComponent
    {
        public Enemy GoalEnemy;
        public Owner Owner = new();
        public Brain Decision = new();
        public Controller EnemyController = new();
        public CoverState Cover = new();
        public Info Info = new();
    }
    public class Owner { public BotWeaponManager WeaponManager = new(); }
    public class BotWeaponManager { public bool HaveBullets=true; public ReloadState Reload = new(); }
    public class ReloadState { public bool Reloading; }
    public class Brain
    {
        public SAIN.Preset.Shared.Enums.ECombatDecision CurrentCombatDecision;
        public Ammo SelfActionDecisions = new();
    }
    public class Ammo { public bool LowOnAmmo(float threshold) => false; }
    public class CoverState { public bool SprintingToCover; }
    public class Controller { public Events Events = new(); }
    public class Events { public Action<string,Enemy> OnEnemyRemoved; }
    public class Info { public Personality PersonalitySettings = new(); }
    public class Personality { public CloseSettings General = new(); }
    public class CloseSettings
    {
        public float DOGFIGHT_PATH_DIST_START=25, DOGFIGHT_PATH_DIST_END=30;
        public float DOGFIGHT_TIMESINCESEEN_START=2, DOGFIGHT_TIMESINCESEEN_END=4;
    }
    public static class TacticalRoleScope { public static bool Supports(BotComponent bot) => true; }
    public static class TacticalIntegration { public static bool Allows(BotComponent bot) => true; }
}
