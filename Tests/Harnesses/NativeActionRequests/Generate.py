"""Compile the native inventory request and low-ceiling branch against controllable EFT boundaries."""
from pathlib import Path
src = Path(__file__).resolve().parents[3] / "SAIN/Classes/Bot"
weapon = (src / "Info/CombatWeaponSelection.cs").read_text(encoding="utf-8-sig")
move = (src / "Tactics/ContactManeuvers.cs").read_text(encoding="utf-8-sig")
feint = (src / "Tactics/ContactManeuvers.Cover.cs").read_text(encoding="utf-8-sig")
assert 'feint.JumpResult(TryJump("M14"' in feint
assert 'return TryNativeJump(feature, landing);' in move
assert weapon.count('Draw(bot, pistol, EquipmentSlot.Holster, "W02", now)') == 2
assert weapon.count('now < _retryAt') >= 2
request = weapon[weapon.index("    private string _readyReceipt;"):weapon.index("    private void Report")]
jump = move[move.index("    private bool TryNativeJump"):move.index("    internal bool AirFireHeld")]
output = Path("obj/Requests.cs")
output.parent.mkdir(exist_ok=True)
world = (src.parents[1] / "Components/BotManagerComponent.cs").read_text(encoding="utf-8-sig")
finder = (src.parents[1] / "Components/CoverFinderComponent.cs").read_text(encoding="utf-8-sig")
controller = (src.parents[1] / "Components/GrenadeController.cs").read_text(encoding="utf-8-sig")
reaction = (src / "WeaponFunction/Grenades/GrenadeReactionClass.cs").read_text(encoding="utf-8-sig")
bind = world[world.index("    public GlobalEventDispatcher BotEventHandler"):world.index("    public GameWorldComponent SAINGameWorld")]
subscribe = controller[controller.index("    public void Subscribe("):controller.index("    public void GrenadeCollided(")]
receive = reaction[reaction.index("    private void BindGrenadeController("):reaction.index("    public override void ManualUpdate()")]
search = finder[finder.index("    public void LookForCover()"):finder.index("    private float _nextGet")]
output.write_text("partial class Probe {"+request+jump+"} partial class Dispatch {"+bind+"} partial class GrenadeController {"+subscribe+"} partial class Recipient {"+receive+"} partial class Scan {"+search+"}", encoding="utf-8")

api = (src.parents[1] / "Interop/SAINExternal.Actions.cs").read_text(encoding="utf-8-sig")
capabilities = api[api.index("    public static int GetPatrolHandoffCapabilities"):api.index("    public static string GetActiveAssaultReason")]
Path("obj/Handoff.cs").write_text("namespace Handoff; partial class Api {" + capabilities + "}", encoding="utf-8")

mag = (src / "Info/MagazineRecoveryActionState.cs").read_text(encoding="utf-8-sig")
def between(text, start, end):
    return text[text.index("    " + start):text.index("    " + end)]
methods = (between(mag,"internal bool CanRecover()", "internal void Stop()")
           + between(mag,"internal void Abandon()", "internal void Dispose()")
           + between(mag,"internal bool Steer()", "private static float Length"))
Path("obj/Magazine.cs").write_text("namespace MagazineCase; partial class Recover {" + methods.replace("Vector3.up", "System.Numerics.Vector3.UnitY").replace("Vector3.Distance", "System.Numerics.Vector3.Distance") + "}", encoding="utf-8")
