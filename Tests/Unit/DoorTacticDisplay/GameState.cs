using SAIN.Components;
using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.Mover;
using SAIN.SAINComponent.Classes.Tactics;

namespace SAIN
{
    internal static class SAINPlugin
    {
        internal static bool NativeStartupComplete = true;
        internal static PresetState LoadedPreset = new();
    }

    internal class PresetState
    {
        public PresetState GlobalSettings => this;
        public PresetState General => this;
        public PresetState Doors => this;
        public PresetState DoorTactics => this;
        public bool Enabled = true;
        public bool NativeDoorEntry = true;
    }

    internal static class SAINEnableClass
    {
        internal static BotComponent Bot;
        internal static bool GetSAIN(string id, out BotComponent bot) => (bot = id == "subject" ? Bot : null) != null;
    }
}

namespace SAIN.Components
{
    internal class BotManagerComponent
    {
        internal static BotManagerComponent Instance = new();
        internal object BotSpawnController = new();
    }

    internal class BotComponent
    {
        internal object BotActivation = new();
        internal bool SAINLayersActive = true, Eligible = true, HasAuthority = true;
        internal ESAINLayer ActiveLayer = ESAINLayer.Combat;
        internal string TacticalOwner = "combat";
        internal DoorTacticClass DoorTactic = new();
        internal DoorOpener DoorOpener = new();
        internal DecisionState Decision = new();
        internal object CurrentAction;
    }

    internal class DecisionState { internal ECombatDecision CurrentCombatDecision = ECombatDecision.DoorTactic; }
}

namespace SAIN.Preset.Shared.Enums { internal enum ECombatDecision { None, DoorTactic, Search } }
namespace SAIN.SAINComponent.Classes
{
    internal static class TacticalRoleScope { internal static bool Supports(BotComponent bot) => bot.Eligible; }
    internal static class TacticalIntegration { internal static bool Allows(BotComponent bot) => bot.HasAuthority; }
}

namespace SAIN.SAINComponent.Classes.Mover
{
    internal class DoorOpener
    {
        internal bool HasTacticalEntry;
        internal bool EntryBreachObserved;
        internal DoorEntryAttempt.Stage? ActiveEntryPhase;
    }
}

namespace SAIN.SAINComponent.Classes.Tactics
{
    public partial class DoorTacticClass
    {
        internal bool Active = true;
        internal object LiveSession = new();
        internal EPlan Plan = EPlan.Peek;
        internal EStep Step = EStep.MoveToStack;
        internal int PeekStyle;
        internal bool JumpedOut, JumpedBack;
    }
}

namespace SAIN.Layers.Combat.Solo
{
    internal class DoorTacticAction
    {
        internal object ExecutingSession;
        internal bool IsExecuting(object session) => session != null && ReferenceEquals(ExecutingSession, session);
    }
}
