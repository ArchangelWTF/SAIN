using EFT;
using SAIN;
using SAIN.SAINComponent.Classes.Mover;

int checks = 0;
void Expect(bool actual, bool expected, string message)
{
    if (actual != expected) throw new Exception(message);
    ++checks;
}

bool Frame(DoorOpener doors, EPlayerState state, float now)
{
    doors.Player.MovementContext.CurrentState.Name = state;
    return doors.HoldForNativeBreach(now);
}

var doors = new DoorOpener();
doors.Player.HandsController = null;
doors.BotOwner.DoorOpener.Interacting = true;
foreach (var state in new[] {EPlayerState.Idle, EPlayerState.Open, EPlayerState.Approach, EPlayerState.DoorInteraction})
    Expect(Frame(doors, state, 10), false, "Ordinary interactions must not arm a breach wait");

Expect(Frame(doors, EPlayerState.BreachDoor, 12), true, "This actor is kicking");
Expect(Frame(doors, EPlayerState.BreachDoor, 12.5f), true, "Native state owns the motion");
foreach (var state in new[] {EPlayerState.Approach, EPlayerState.Open, EPlayerState.DoorInteraction})
    Expect(Frame(doors, state, 13), true, "Native transition follows the kick");
Expect(Frame(doors, EPlayerState.Idle, 14), true, "EFT door opener is still interacting");
doors.BotOwner.DoorOpener.Interacting = false;
Expect(Frame(doors, EPlayerState.Idle, 14.1f), true, "Weapon is still unavailable");
doors.Player.HandsController = new GrenadeHands();
Expect(Frame(doors, EPlayerState.Idle, 14.2f), true, "Grenade hands are not a ready weapon");
doors.Player.HandsController = new Hands();
doors.BotOwner.WeaponManager.HaveBullets = false;
Expect(Frame(doors, EPlayerState.Idle, 14.3f), true, "Empty weapon");
doors.BotOwner.WeaponManager.HaveBullets = true;
Expect(Frame(doors, EPlayerState.Idle, 14.4f), false, "Complete interaction restores routing");
doors.Player.HandsController = null;
Expect(Frame(doors, EPlayerState.Idle, 15), false, "An unrelated later equipment change must not block movement");

doors = new DoorOpener();
Expect(Frame(doors, EPlayerState.BreachDoor, 20), true, "New session");
Expect(Frame(doors, EPlayerState.BreachDoor, 27.99f), true, "Wait until the watchdog expires");
Expect(Frame(doors, EPlayerState.BreachDoor, 28), false, "Eight second timeout");
Expect(Frame(doors, EPlayerState.BreachDoor, 45), false, "Same stuck animation must not rearm the watchdog");
Expect(Frame(doors, EPlayerState.Idle, 46), false, "Leave the timed out animation");
Expect(Frame(doors, EPlayerState.BreachDoor, 47), true, "A new kick may be observed");
Expect(Frame(doors, EPlayerState.BreachDoor, 44), false, "Clock reversal ends the wait");

var exclusions = new Dictionary<string, Action<DoorOpener>>
{
    ["disabled setting"] = _ => SAINPlugin.LoadedPreset.GlobalSettings.General.Doors.NativeDoorEntry = false,
    ["inactive SAIN layer"] = d => d.Bot.SAINLayersActive = false,
    ["excluded bot role"] = d => d.Bot.Supported = false,
    ["authority loss"] = d => d.Bot.Authority = false,
    ["missing enemy"] = d => d.Bot.GoalEnemy = null,
    ["invalid profile"] = d => d.Bot.GoalEnemy.EnemyProfileId = "",
    ["self"] = d => d.Bot.GoalEnemy.EnemyProfileId = d.Bot.ProfileId,
    ["squadmate"] = d => d.Bot.Squad.Members.Add(d.Bot.GoalEnemy.EnemyProfileId, new object()),
    ["same native group"] = d => d.Bot.GoalEnemy.EnemyPlayer.AIData = new AIData
        { BotOwner = new Owner { BotsGroup = d.BotOwner.BotsGroup } },
    ["native group member"] = d =>
    {
        d.Bot.GoalEnemy.EnemyPlayer.AIData = new AIData();
        d.BotOwner.BotsGroup.Member = d.Bot.GoalEnemy.EnemyPlayer.AIData.BotOwner;
    }
};
foreach (var (name, exclude) in exclusions)
{
    var before = new DoorOpener();
    var during = new DoorOpener();
    Expect(Frame(during, EPlayerState.BreachDoor, 60), true, name + " control");
    exclude(before);
    exclude(during);
    Expect(Frame(before, EPlayerState.BreachDoor, 60), false, name + " before kick");
    Expect(Frame(during, EPlayerState.BreachDoor, 61), false, name + " during kick");
    SAINPlugin.LoadedPreset = new Preset();
}
Console.WriteLine($"{checks} native breach animation checks passed");
