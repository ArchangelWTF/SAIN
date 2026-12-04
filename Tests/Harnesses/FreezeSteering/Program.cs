using EFT;
using SAIN.Layers.Combat.Solo;
using SAIN.SAINComponent.Classes.EnemyClasses;

int checks = 0;
void Case(string label, bool? visible, bool shot, bool cover, int? aim, bool watch, string expected)
{
    var actor = new BotOwner { GoalEnemy = visible is bool v ? new Enemy { IsVisible = v } : null,
        CanShoot = shot, ContactMotion = new Motion { OwnsCoverAction = cover, CoverLookPoint = aim, Watch = watch } };
    new FreezeAction(actor).OnSteeringTicked();
    var calls = string.Join(",", actor.Calls);
    if (calls != expected) throw new Exception($"{label}: got {calls}, expected {expected}");
    checks++;
}
Case("No enemy", null, false, false, null, false, "native");
Case("Visible enemy", true, false, true, 42, true, "native");
Case("Shot takes precedence over a feint", false, true, true, 42, true, "shoot");
Case("Shot takes precedence over an approach", false, true, false, null, true, "shoot");
Case("Hidden enemy with feint", false, false, true, 42, true, "shoot,aim:42");
Case("Movement owned by relocation", false, false, true, null, true, "shoot,steer");
Case("Relocation holds the last known contact direction on arrival", false, false, true, 17, true, "shoot,aim:17");
Case("Approach accepted", false, false, false, null, true, "shoot,watch");
Case("Approach declined", false, false, false, null, false, "shoot,watch,steer");
Console.WriteLine($"{checks} native FreezeAction steering scenarios passed.");
