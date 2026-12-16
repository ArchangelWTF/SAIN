from pathlib import Path
import re
src = Path(__file__).resolve().parents[3] / "SAIN"

def source(name):
    return (src / name).read_text(encoding="utf-8-sig")

def method(text, name):
    member = re.search(r"(?m)^    (?:private|internal|public) [^\n;=]*\b" + name + r"\([^;{]*?\)\n    \{[\s\S]*?^    }", text)
    if not member:
        raise ValueError(name)
    return member[0]

def portion(text, first, end):
    return text[text.index(first):text.index(end,text.index(first))]

_recovery = source("Layers/AfterContactLayer.cs")
squad = source("Classes/Bot/Tactics/SquadCombatClass.cs")
contact = source("Classes/Bot/Tactics/ContactManeuvers.cs")
shoot = source("Classes/Bot/WeaponFunction/SAINShootData.cs")
register = source("Plugin/BigBrainHandler.cs")
chunks = ["using SAIN.Layers;", "using SAIN.SAINComponent.Classes.Tactics;", "namespace Handoffs;", "partial class Recovery {"]
chunks += [method(_recovery,n) for n in ("Available","Act","Move","StopRoute","Set")]
chunks += ["}","partial class SquadProbe {"]
chunks += [method(squad,n) for n in ("OrderSquadMove","BackDoorTimeUp","TryStartCrossfire","StartFlank","RingRadii","SampleNav","Flat")]
# Use the exact ring and sidestep code preceding the native _route/physics checks.
angle=method(squad,"FindAnglePoint")
chunks += ["private void BuildAngles(Vector3 enemyPos,Vector3 reference,bool indoor) {",
           portion(angle,"        Vector3 fromEnemy","        float bestPath"),
           portion(angle,"        _candidates.Clear();","        Vector3 refDir"),"}","}"]
cover=source("Classes/Bot/Tactics/ContactManeuvers.Cover.cs")
chunks += ["partial class ContactProbe {",portion(cover,"    private bool ThrowingRelocationGrenade","    internal string SelectCoverAction"), portion(contact,"    private bool HandsAvailable","    private CombatStepFrame Capture"),"}"]
chunks += ["partial class Shooting {",method(shoot,"GetEnemyToShoot"),"}"]
registrations=[line.strip() for line in register.splitlines() if "AddCustomLayer(typeof(" in line and any(n in line for n in ["AfterContactLayer","MagazineRecoveryLayer"])]
assert len(registrations)==2
chunks += ["partial class Registry { internal void Load() {", *registrations, "} }"]
door=source("Classes/Bot/Tactics/DoorTacticClass.cs")
obs=source("Classes/Bot/Decision/EnemyDecisionClass.Observation.cs")
chunks += ["partial class Woods {", method(obs,"ObserveNativeCover"),method(door,"TryResumeInterruptedDoor"),
           portion(door,"    private bool HasResumeFor","    internal bool TryResumeInterruptedDoor"),"}"]
flash=source("Classes/Bot/Sense/BotFlashedClass.cs")
chunks += ["partial class Flash {",method(flash,"StartFlash"),method(flash,"RefreshFlash"),method(flash,"ApplyGasFlash"),
           portion(flash,"    public void ApplyFlash","    // Gas"),"}"]
# Drive the actual actor loop and its native distance, dispersion and group reporting.
explosions=source("Components/GrenadeController.cs")
chunks += ["partial class Explosions {",method(explosions,"RegisterGrenadeExplosionForSAINBots"),"}"]
chunks += ["partial class Woods {", portion(door,"    private bool TacticsOn","    private bool HasResumeFor"),
           method(door,"ShallClearOnSearch"),
           "private bool DoorAge(Enemy enemy,bool searchClear,bool resuming,out string reason){",
           portion(door,"        if (\n            !DoorContactWindow.IsCurrent","        if (!FindDoor(lastKnown.Value"),
           'reason="";return true;}',"}"]
chunks += ["partial class SquadProbe {", "private bool Offer(Enemy enemy, Vector3? known, out string reason){",
           'reason="none";',portion(squad,"        if (!BotOwner.Memory.IsUnderFire && Settings.Crossfire","    private static readonly List<(Vector3 point"),"}"]
out=Path("obj/Native.cs")
out.parent.mkdir(exist_ok=True)
out.write_text("\n".join(chunks),encoding="utf-8")
