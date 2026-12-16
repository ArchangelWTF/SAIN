using EFT;
using SAIN.Components;
using SAIN.Helpers.Events;
using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.Decision;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.SubComponents.CoverFinder;
using UnityEngine;
using UnityEngine.AI;

namespace EFT
{
    public enum WildSpawnType { pmcUSEC, bossTagilla, bossTagillaAgro }
    public enum ETagStatus { Healthy, Injured, Dying }
    public class BotOwner
    {
        public WeaponManager WeaponManager = new();
        public Patrol PatrollingData = new();
        public BotMemory Memory = new();
    }
    public class BotMemory { public bool IsUnderFire; }
    public class WeaponManager
    {
        public bool IsMelee, HaveBullets = true;
        public Melee Melee = new();
        public Selector Selector = new();
    }
    public class Melee { public bool ShallEndRun; }
    public class Selector { public void ChangeToMain() { } }
    public class Patrol { public void Pause() { } }
}

namespace SAIN.Helpers.Events
{
    public class ToggleEvent
    {
        public bool Value;
        public event Action<bool> OnToggle;
        public void CheckToggle(bool value, float time)
        {
            Value = value;
            OnToggle?.Invoke(value);
        }
    }
}
namespace SAIN.SAINComponent.Classes.EnemyClasses
{
    public class Enemy
    {
        public bool IsZombie;
        public float RealDistance = 10;
        public PathInfo Path = new();
        public StatusInfo Status = new();
        public BotOwner BotOwner = new();
    }
    public class PathInfo { public NavMeshPathStatus PathToEnemyStatus; public float PathLength = 10; }
    public class StatusInfo { public EEnemyAction VulnerableAction; public int NumberOfSearchesStarted; }
}
namespace SAIN.SAINComponent.SubComponents.CoverFinder
{
    public class CoverPoint { public CoverStatus PathDistanceStatus; public CoverData CoverData = new(); }
    public class CoverData { public bool IsBad; }
}
namespace SAIN.Components
{
    public class BotComponent
    {
        public SAINDecisionClass Decision;
        public BotOwner BotOwner = new();
        public ActorActivation BotActivation = new();
        public ActorMemory Memory = new();
        public ActorInfo Info = new();
        public Grenades Grenade = new();
        public Enemies EnemyController = new();
        public BotMedical Medical = new();
        public BotCover Cover = new();
        public TestMover Mover = new();
        public bool SAINLayersActive = true;
        public Vector3 Position;
        public Enemy GoalEnemy => EnemyController.Selected;
        public int GetInstanceID() => GetHashCode();
    }
    public class ActorActivation { public ToggleEvent BotActiveToggle = new(); }
    public class ActorMemory { public HealthInfo Health = new(); }
    public class HealthInfo { public ETagStatus HealthStatus; }
    public class ActorInfo { public ActorProfile Profile = new(); }
    public class ActorProfile { public WildSpawnType WildSpawnType; }
    public class Grenades { public Reaction GrenadeReactionClass = new(); }
    public class Reaction { public bool Avoid; public bool ShallAvoidGrenade() => Avoid; }
    public class Enemies
    {
        public Enemy Selected = new();
        public List<Enemy> KnownEnemies = [];
        public Enemy ChooseEnemy() => Selected;
    }
    public class BotMedical { public Injury HitByEnemy = new(); }
    public class Injury
    {
        public bool TakeCover;
        public bool TrySelectIncomingFireCover(Enemy enemy, ESquadDecision squad) => TakeCover;
        public void RecordIncomingFireDecision(ECombatDecision decision, Enemy enemy) { }
    }
    public class BotCover { public bool HasCover; public CoverPoint CoverPoint_MovingTo; }
}
namespace SAIN.SAINComponent.Classes.Decision
{
    public interface IBotClass { }
    public class BotSubClass<T>(T owner) where T : SAINDecisionClass
    {
        protected T BaseClass => owner;
        protected BotComponent Bot => owner.Bot;
        protected BotOwner BotOwner => owner.Bot.BotOwner;
        public virtual void Init() { }
        public virtual void ManualUpdate() { }
        public virtual void Dispose() { }
    }
    public class SAINDecisionClass
    {
        public readonly BotComponent Bot;
        public readonly BotDecisionManager Manager;
        public SAINDecisionClass()
        {
            Bot = new() { Decision = this };
            Manager = new(this);
        }
        public CloseContact DogFightDecision = new();
        public EnemyChoices EnemyDecisions = new();
        public SelfActions SelfActionDecisions = new();
        public SquadChoices SquadDecisions = new();
        public bool RunningToCover;
        public ESelfActionType CurrentSelfDecision => Manager.CurrentSelfDecision;
        public ECombatDecision CurrentCombatDecision => Manager.CurrentCombatDecision;
        public float TimeSinceChangeDecision => Manager.TimeSinceChangeDecision;
    }
    public class CloseContact { public bool DogFightActive; }
    public class EnemyChoices
    {
        public bool? DebugShallSearch;
        public int Calls;
        public Func<ECombatDecision> Offer;
        public bool GetDecision(out ECombatDecision result, Enemy enemy, List<Enemy> actors)
        {
            Calls++;
            result = Offer();
            return result != ECombatDecision.None;
        }
        public bool PostBlocked;
        public bool NeedsPostDetour(Enemy enemy, ESquadDecision order) => PostBlocked;
        public bool ProposesManeuver { get; set; }
        public int Dropped;
        public int Observed;
        public void DropProposedTactic() => Dropped++;
        public void ObserveNativeDecision(Enemy enemy, ECombatDecision solo, ESquadDecision squad, ESelfActionType self) => Observed++;
    }
    public class SelfActions
    {
        public ESelfActionType Selected;
        public bool GetDecision(out ESelfActionType result, Enemy enemy)
        {
            result = Selected;
            return Selected != ESelfActionType.None;
        }
    }
    public class SquadChoices
    {
        public ESquadDecision Selected;
        public bool GetDecision(out ESquadDecision result, Enemy enemy)
        {
            result = Selected;
            return result != ESquadDecision.None;
        }
    }
}
#if DEBUG
namespace SAIN
{
    public static class SAINPlugin
    {
        public static bool DebugMode;
        public static ECombatDecision ForceSoloDecision;
        public static ESquadDecision ForceSquadDecision;
        public static ESelfActionType ForceSelfDecision;
    }
}
#endif
