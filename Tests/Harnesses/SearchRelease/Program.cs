using SAIN.Components.BotComponentSpace.Classes.EnemyClasses;
using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using SAIN.Layers.Combat.Solo;
using UnityEngine.AI;

var fixture = new EnemyKnownChecker();
var enemy = fixture.Enemy;
var bot = enemy.Bot;
bot.GoalEnemy = bot.Search.SearchTarget = enemy;
bot.Decision.CurrentCombatDecision = ECombatDecision.SeekCover;
enemy.Path.PathToEnemyStatus = NavMeshPathStatus.PathInvalid;
void Hold(int from, int until)
{
    for (int tick = from; tick < until; tick++) Expect(tick, null);
}
void Expect(int tick, string expected)
{
    string actual = fixture.Tick(tick);
    if (actual != expected) throw new Exception($"Tick {tick}: expected '{expected}', got '{actual}'");
}
Hold(0, 44);
bot.Aim.AimStatus = AimStatus.Aiming;
Hold(44, 99);
bot.Aim.AimStatus = AimStatus.NoTarget;
Hold(99, 144);
Expect(144, "unreachable-stale-seek-cover");
bot.Decision.CurrentCombatDecision = ECombatDecision.Search;
bot.CurrentAction = new SearchAction();
enemy.Path.PathToEnemyStatus = NavMeshPathStatus.PathComplete;
bot.Search.SearchActive = true;
bot.Search.PathFinder.TargetPlace = enemy.KnownPlaces.LastKnownPlace;
bot.Search.CurrentState = ESearchMove.Peek;
Hold(145, 210);
bot.Search.CurrentState = ESearchMove.None;
Hold(210, 254);
bot.Mover.ActivePath = new() {Status = EBotMoveStatus.Moving};
Hold(254, 260);
bot.Mover.ActivePath.Status = EBotMoveStatus.Complete;
Hold(260, 305);
Expect(305, "search-stalled-before-first-move");
bot.Info.Profile.IsPMC = false;
bot.Info.Profile.WildSpawnType = WildSpawnType.assault;
bot.Decision.CurrentCombatDecision = ECombatDecision.SeekCover;
bot.Cover.CoverInUse = new() { BotInThisCover = true };
enemy.KnownPlaces.BotDistanceFromLastKnown = 214;
Hold(306, 350);
enemy.KnownPlaces.TimeLastKnownUpdated = 350;
Hold(350, 440);
Expect(440, "distant-stale-scav-cover");
enemy.InLineOfSight = true;
Hold(441, 541);
enemy.InLineOfSight = false;
enemy.KnownPlaces.BotDistanceFromLastKnown = 37;
Hold(541, 641);
Console.WriteLine("Native search release: unreachable cover, deliberate aim, complete path, peek and idle reset passed.");

namespace EFT { }
public enum WildSpawnType { pmc, assault }
namespace SAIN.SAINComponent.Classes { }
namespace UnityEngine.AI { public enum NavMeshPathStatus { PathInvalid, PathComplete } }
namespace SAIN.Layers.Combat.Solo { public class SearchAction { } }
namespace SAIN.Preset.Shared.Enums {
    public enum ECombatDecision { Search, SeekCover }
    public enum ESelfActionType { None }
    public enum ESquadDecision { None }
}
namespace SAIN.Models.Enums {
    public enum AimStatus { NoTarget, Aiming }
    public enum EShootReason { None }
    public enum ESearchMove { None, Peek }
    public enum EBotMoveStatus { None, Moving, Complete }
}
namespace SAIN.Components.BotComponentSpace.Classes.EnemyClasses {
    public partial class EnemyKnownChecker {
        public readonly TestEnemy Enemy = new();
        public string Tick(float now) => CheckTacticalSearch(now);
    }
    public static class TacticalRoleScope { public static bool Supports(TestBot bot, object opponent) => true; }
    public static class TacticalIntegration { public static bool Allows(TestBot bot) => true; }
    public static class SAINPlugin {
        public static readonly Preset LoadedPreset = new();
        public class Preset { public Global GlobalSettings = new(); }
        public class Global { public General General = new(); }
        public class General { public Config TacticalSearch = new(); }
        public class Config { public bool ForgetEmptySearch = true; public float ForgetAfterSilence = 20, AmbushRadius = 45; }
    }
    public class TestEnemy {
        public object EnemyPlayer = new();
        public TestBot Bot = new();
        public Memory KnownPlaces = new();
        public Threat Status = new();
        public bool IsVisible, InLineOfSight;
        public PathInfo Path = new();
    }
    public class Memory { public Place LastKnownPlace = new(); public float TimeLastKnownUpdated, BotDistanceFromLastKnown; }
    public class Place { public bool HasArrivedPersonal, HasArrivedSquad; public Position Position; }
    public struct Position { public float x,y,z; }
    public class Threat { public bool ShotAtMeRecently, ShotMeRecently; }
    public class PathInfo { public NavMeshPathStatus PathToEnemyStatus; }
    public class TestBot {
        public TestEnemy GoalEnemy;
        public bool SAINLayersActive = true;
        public Position Position;
        public Info Info = new();
        public Decision Decision = new();
        public Aim Aim = new();
        public Suppression Suppression = new();
        public Manual ManualShoot = new();
        public Owner BotOwner = new();
        public Medical Medical = new();
        public Door DoorTactic = new();
        public Enemies EnemyController = new();
        public Search Search = new();
        public Mover Mover = new();
        public object CurrentAction;
        public Cover Cover = new();
    }
    public class Info { public Profile Profile = new(); }
    public class Profile { public bool IsPMC = true, IsPlayerScav; public WildSpawnType WildSpawnType; }
    public class Decision {
        public ECombatDecision CurrentCombatDecision; public ESelfActionType CurrentSelfDecision; public ESquadDecision CurrentSquadDecision;
        public EnemyDecisions EnemyDecisions = new();
    }
    public class EnemyDecisions {
        public bool TacticalDecisionOwnsMovement;
        public bool IsNativeFallbackFor(TestEnemy e, float now) => true;
        public bool AllSearchRoutesRefused(TestEnemy e, float stamp) => false;
    }
    public class Aim { public AimStatus AimStatus; }
    public class Suppression { public bool IsSuppressed; }
    public class Manual { public EShootReason Reason; }
    public class Owner { public Shots ShootData = new(); public Fire Memory = new(); }
    public class Shots { public bool Shooting; }
    public class Fire { public bool IsUnderFire; }
    public class Medical { public float TimeSinceShot = 60; }
    public class Door { public bool Active; }
    public class Enemies { public TestEnemy[] KnownEnemies = []; }
    public class Search { public bool SearchActive; public ESearchMove CurrentState; public TestEnemy SearchTarget; public Finder PathFinder = new(); }
    public class Finder { public Place TargetPlace; }
    public class Mover { public bool Moving; public Route ActivePath; }
    public class Route { public EBotMoveStatus Status; }
    public class Cover { public Spot CoverInUse; }
    public class Spot { public bool BotInThisCover; }
}
