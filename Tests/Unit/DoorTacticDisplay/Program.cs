using SAIN;
using SAIN.Components;
using SAIN.Interop;
using SAIN.Layers.Combat.Solo;
using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.Mover;
using SAIN.SAINComponent.Classes.Tactics;

var bot = SAINEnableClass.Bot = new BotComponent();
var action = new DoorTacticAction();
var settings = SAINPlugin.LoadedPreset;
string Read() => SAINExternal.GetActiveDoorTactic("subject");
int checkedCases = 0;
void Require(bool condition, string reason)
{
    if (!condition) throw new Exception(reason);
    checkedCases++;
}

Require(SAINExternal.GetActiveDoorTactic(null) == null && SAINExternal.GetActiveDoorTactic("other") == null, "Unknown profile");
Require(Read() == null, "A session selected before its action starts stays hidden");
bot.CurrentAction = action;
Require(Read() == null, "No execution tick yet");
action.ExecutingSession = bot.DoorTactic.LiveSession;
foreach (var plan in Enum.GetValues<DoorTacticClass.EPlan>())
foreach (var step in Enum.GetValues<DoorTacticClass.EStep>())
{
    bot.DoorTactic.Plan = plan;
    bot.DoorTactic.Step = step;
    string expected = plan == 0 || step == 0 ? null : $"SAIN:Door:{plan}:{step}";
    Require(Read() == expected, $"Unexpected token for {plan}/{step}");
}
string stable = Read();
for (int i = 0; i < 10_000; i++) _ = Read();
long before = GC.GetAllocatedBytesForCurrentThread();
for (int i = 0; i < 10_000; i++) if (!ReferenceEquals(Read(), stable)) throw new Exception("Unstable token");
long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
Require(allocated == 0, $"Repeated reads allocated {allocated} bytes");
bot.DoorTactic.Plan = DoorTacticClass.EPlan.Peek;
bot.DoorTactic.Step = DoorTacticClass.EStep.PeekOut;
bot.DoorTactic.PeekStyle = 1;
Require(Read() == "SAIN:Door:JumpPeek:PeekOut", "Planned jump is distinct from a confirmed jump");
bot.DoorTactic.JumpedOut = true;
Require(Read() == "SAIN:Door:JumpPeek:JumpOut", "Confirmed outward jump");
bot.DoorTactic.Step = DoorTacticClass.EStep.PeekBack;
Require(Read() == "SAIN:Door:JumpPeek:PeekBack", "Previous outward jump cannot confirm a jump back");
bot.DoorTactic.JumpedBack = true;
Require(Read() == "SAIN:Door:JumpPeek:JumpBack", "Confirmed return jump");
bot.DoorTactic.PeekStyle = 3;
Require(Read() == "SAIN:Door:GroundPeek:PeekBack", "Ground peek return");
bot.DoorTactic.Step = DoorTacticClass.EStep.PeekOut;
Require(Read() == "SAIN:Door:GroundPeek:PeekOut", "Ground peek out");
bot.DoorTactic.Step = DoorTacticClass.EStep.StepPeekOut;
Require(Read() == "SAIN:Door:Peek:StepPeekOut", "Subsequent step-peek keeps its identity");
bot.DoorTactic.PeekStyle = 2;
bot.DoorTactic.Step = DoorTacticClass.EStep.RunByAcross;
Require(Read() == "SAIN:Door:Peek:RunByAcross", "Run-by keeps its native step");
bot.DoorTactic.LiveSession = new object();
Require(Read() == null, "Replacing a session cannot expose its predecessor's action");
action.ExecutingSession = null;
Require(Read() == null, "Stopped action");
action.ExecutingSession = bot.DoorTactic.LiveSession;
bot.Decision.CurrentCombatDecision = ECombatDecision.Search;
Require(Read() == null, "Different combat decision");
bot.DoorOpener.HasTacticalEntry = true;
Require(Read() == null, "A pending entry also suppresses the paused combat plan");
foreach (var phase in Enum.GetValues<DoorEntryAttempt.Stage>())
{
    bot.DoorOpener.ActiveEntryPhase = phase;
    string expected = phase is DoorEntryAttempt.Stage.Completed or DoorEntryAttempt.Stage.Ended ? null : $"SAIN:Door:Entry:{phase}";
    Require(Read() == expected, $"Entry phase {phase}");
}
bot.DoorOpener.ActiveEntryPhase = DoorEntryAttempt.Stage.Crossing;
bot.DoorOpener.EntryBreachObserved = true;
Require(Read() == "SAIN:Door:Entry:Crossing", "Current crossing takes precedence over past breach");
bot.DoorOpener.ActiveEntryPhase = DoorEntryAttempt.Stage.Interacting;
Require(Read() == "SAIN:Door:Entry:Breached", "Own confirmed native interaction");
bot.DoorOpener.ActiveEntryPhase = null;
Require(Read() == null, "A breach record cannot activate a stale entry");
bot.DoorOpener.ActiveEntryPhase = DoorEntryAttempt.Stage.Crossing;
settings.NativeDoorEntry = false;
Require(Read() == null, "Disabled native entry");
settings.NativeDoorEntry = true;
bot.ActiveLayer = ESAINLayer.Squad;
Require(Read() == "SAIN:Door:Entry:Crossing", "Active squad entry");
bot.Decision.CurrentCombatDecision = ECombatDecision.DoorTactic;
bot.DoorOpener.HasTacticalEntry = false;
Require(Read() == null, "Regular solo action cannot leak into squad layer");
bot.ActiveLayer = ESAINLayer.Combat;
foreach (bool entry in new[] { true, false })
{
    bot.DoorOpener.HasTacticalEntry = entry;
    foreach (var layer in Enum.GetValues<ESAINLayer>().Except(new[] { ESAINLayer.Combat, ESAINLayer.Squad }))
    {
        bot.ActiveLayer = layer;
        Require(Read() == null, $"Foreign layer {layer}");
    }
    bot.ActiveLayer = ESAINLayer.Combat;
    bot.TacticalOwner = "orbit"; Require(Read() == null, "External owner"); bot.TacticalOwner = "combat";
    bot.HasAuthority = false; Require(Read() == null, "External, downed, dormant or ending"); bot.HasAuthority = true;
    bot.Eligible = false; Require(Read() == null, "Role disabled"); bot.Eligible = true;
    settings.Enabled = false; Require(Read() == null, "Tactics disabled"); settings.Enabled = true;
    bot.SAINLayersActive = false; Require(Read() == null, "Suspended layer"); bot.SAINLayersActive = true;
    SAINPlugin.NativeStartupComplete = false; Require(Read() == null, "Incomplete startup"); SAINPlugin.NativeStartupComplete = true;
}
SAINEnableClass.Bot = null;
Require(Read() == null, "Despawned subject");
Console.WriteLine($"{checkedCases} native door display assertions passed");
