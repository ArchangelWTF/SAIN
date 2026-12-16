namespace SAIN.Preset.Shared.Enums
{
    public enum ECombatDecision { Freeze }
    public enum ESquadDecision { None, CoverSquadThrow }
}
namespace SAIN.SAINComponent.Classes.EnemyClasses { public class Enemy { public bool IsVisible; } }
namespace DrakiaXYZ.BigBrain.Brains { public class CustomLayer { public class ActionData { } } }
namespace EFT
{
    using SAIN.Preset.Shared.Enums;
    using SAIN.SAINComponent.Classes.EnemyClasses;
    public class BotOwner
    {
        public sealed class Support { public int? CombatSupportLook; }
        public Support AfterContact = new();
        public Decisions Decision = new();
        public SquadState Squad = new();
        public readonly List<string> Calls = new();
        public bool CanShoot;
        public Enemy GoalEnemy;
        public Motion ContactMotion;
        public Motion ActiveContactMotion() { if (ContactMotion != null) ContactMotion.Calls = Calls; return ContactMotion; }
        public Door DoorTactic = new();
        public Mover Mover = new();
        public Steering Steering => new(Calls);
    }
    public class Decisions
    {
        public ESquadDecision CurrentSquadDecision;
        public EnemyChoices EnemyDecisions = new();
    }
    public class EnemyChoices { public int? LossWatchPoint; }
    public class SquadState { public Team SquadInfo = new(); }
    public class Team { public ThrowState CoordinatedThrow = new(); }
    public class ThrowState { public void Holding(BotOwner member) => member.Calls.Add("holding"); }
    public class Door { public void TickRecovery(ECombatDecision _) {} }
    public class Mover { public Pose Pose = new(); public void Stop() {} }
    public class Pose { public void SetPoseToCover(Enemy _) {} }
    public class Steering(List<string> calls)
    {
        public void LookToPoint(int point) => calls.Add($"aim:{point}");
        public void SteerByPriority(Enemy _) => calls.Add("steer");
    }
    public class Motion
    {
        public List<string> Calls;
        public bool Watch, OwnsCoverAction;
        public int? CoverLookPoint;
        public bool TickCover(Enemy _) => false;
        public bool WatchApproach(Enemy _) { Calls.Add("watch"); return Watch; }
        public void EndCover(string _) {}
    }
}
namespace SAIN.Layers
{
    using DrakiaXYZ.BigBrain.Brains;
    using EFT;
    using SAIN.SAINComponent.Classes.EnemyClasses;
    public interface IBotAction { }
    public abstract class BotAction(BotOwner actor, string name)
    {
        protected BotOwner Bot => actor;
        public string Name => name;
        public abstract void Update(CustomLayer.ActionData data);
        public virtual void OnSteeringTicked() => Bot.Calls.Add("native");
        protected bool TryShootAnyTarget(Enemy _) { Bot.Calls.Add("shoot"); return Bot.CanShoot; }
        public virtual void Stop() { }
        public virtual void Start() { }
    }
}
