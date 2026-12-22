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
bot.Search.CurrentState = ESearchMove.Wait;
Hold(145, 210);
bot.Search.CurrentState = ESearchMove.None;
Hold(210, 254);
bot.Mover.ActivePath = new() {Status = EBotMoveStatus.Moving};
Hold(254, 260);
bot.Mover.ActivePath.Status = EBotMoveStatus.Complete;
Hold(260, 305);
Expect(305, "search-stalled-before-first-move");
// Streets: repeated route refusals with a stale moving path. New evidence and movement reset the clock.
bot.Decision.CurrentCombatDecision = ECombatDecision.SeekCover;
bot.Search.SearchActive = false;
bot.Mover.ActivePath.Status = EBotMoveStatus.Moving;
enemy.KnownPlaces.BotDistanceFromLastKnown = 32f;
bot.Decision.EnemyDecisions.Refused = bot.Decision.EnemyDecisions.Recent = true;
enemy.KnownPlaces.TimeLastKnownUpdated = 305;
Hold(306, 317);
bot.Position.x = 3;
Hold(317, 330);
enemy.KnownPlaces.TimeLastKnownUpdated = 330;
Hold(330, 350);
Expect(350, "pmc-refused-cover-idle");
Expect(351, "pmc-contact-exhausted");
bot.Mover.ActivePath.Status = EBotMoveStatus.Complete;
bot.Decision.EnemyDecisions.Recent = false;
// Streets: TheKingOfReport stays in cover inside his ambush radius after every route failed.
bot.Decision.CurrentCombatDecision = ECombatDecision.SeekCover;
bot.Search.SearchActive = false;
bot.Search.PathFinder.TargetPlace = null;
bot.Cover.CoverInUse = new() { BotInThisCover = true };
enemy.KnownPlaces.BotDistanceFromLastKnown = 32.9f;
enemy.KnownPlaces.TimeLastKnownUpdated = 300;
bot.Decision.EnemyDecisions.Refused = true;
for (int tick = 306; tick < 390; tick++) { bot.Position.x = tick % 2 * .43f; Expect(tick, null); }
Expect(390, "pmc-stale-cover-no-progress");
Expect(391, "pmc-contact-exhausted");
enemy.IsVisible = true;
Expect(392, null);
enemy.IsVisible = false;
// A deliberate hold can outlive the timeout. Return only after falling back.
enemy.KnownPlaces.TimeLastKnownUpdated = 393;
bot.Decision.CurrentCombatDecision = ECombatDecision.Freeze;
bot.Decision.EnemyDecisions.TacticalDecisionOwnsMovement = true;
Hold(393, 497);
bot.Decision.CurrentCombatDecision = ECombatDecision.SeekCover;
Hold(497, 500);
bot.Decision.EnemyDecisions.TacticalDecisionOwnsMovement = false;
Hold(500, 559);
bot.Decision.CurrentCombatDecision = ECombatDecision.Freeze;
Hold(559, 567);
bot.Decision.CurrentCombatDecision = ECombatDecision.SeekCover;
Expect(567, "pmc-stale-cover-no-progress");
enemy.KnownPlaces.TimeLastKnownUpdated = 568;
enemy.KnownPlaces.BotDistanceFromLastKnown = 10f;
Hold(568, 670);
enemy.KnownPlaces.BotDistanceFromLastKnown = 32f;
bot.Decision.EnemyDecisions.Refused = false;
Hold(670, 770);
bot.Decision.EnemyDecisions.Refused = true;
enemy.InLineOfSight = true;
Hold(770, 870);
enemy.InLineOfSight = false;
Hold(870, 928);
enemy.KnownPlaces.TimeLastKnownUpdated = 928;
Hold(928, 984);
bot.Position.x += 3;
Hold(984, 1043);
bot.BotOwner.Memory.IsUnderFire = true;
Hold(1043, 1047);
bot.BotOwner.Memory.IsUnderFire = false;
Hold(1047, 1107);
Expect(1107, "pmc-stale-cover-no-progress");
void CheckCircuit(int first, (float x, float z)[] track)
{
    enemy.KnownPlaces.TimeLastKnownUpdated = first - 110;
    enemy.KnownPlaces.BotDistanceFromLastKnown = 100;
    bot.Decision.EnemyDecisions.Refused = false;
    bot.Mover.ActivePath.Status = EBotMoveStatus.Moving;
    bot.Mover.Moving = true;
    for (int i=0; i<track.Length; i++)
    {
        (bot.Position.x, bot.Position.z) = track[i];
        var result = fixture.Tick(first+i);
        if (result == null) continue;
        if (result != "pmc-stale-cover-circuit" || i<45) throw new Exception(result);
        Console.WriteLine($"Cover circuit released after {i}s");
        Expect(first+i+1,"pmc-contact-exhausted");
        enemy.KnownPlaces.TimeLastKnownUpdated = first+i+2;
        Expect(first+i+2,null);
        return;
    }
    throw new Exception("Streets cover circuit never released");
}
// Bili_Ling on Streets, 13:25 (Satellite X/Z sampled at one second).
CheckCircuit(1300, [
    (136.08f,79.01f), (134.47f,79.05f), (137.23f,78.67f), (139.35f,78.32f), (139.37f,78.31f), (139.37f,78.31f),
    (139.37f,78.31f), (139.37f,78.31f), (139.37f,78.31f), (138.43f,78.99f), (138.43f,78.99f), (135.91f,79.37f),
    (135.18f,79.76f), (135.18f,79.76f), (135.18f,79.76f), (135.18f,79.76f), (135.18f,79.76f), (135.18f,79.76f),
    (137.22f,79.12f), (139.67f,78.38f), (140.01f,79.19f), (142.11f,80.39f), (142.36f,84.86f), (144.93f,89.51f),
    (142.89f,93.36f), (143.24f,96.15f), (143.24f,96.15f), (145.95f,95.78f), (145.02f,95.49f), (142.36f,95.21f),
    (142.58f,92.46f), (144.53f,90.05f), (144.21f,87.76f), (143.09f,86.44f), (144.2f,84.29f), (145.21f,81.77f),
    (144.75f,81.31f), (144.85f,83.4f), (142.73f,85.32f), (144.81f,89.25f), (144.81f,89.25f), (142.62f,91.19f),
    (141.68f,90.89f), (143.83f,90.45f), (144.88f,89.14f), (142.41f,85.72f), (141.63f,80.12f), (140.7f,78.77f),
    (137.56f,78.13f), (137.97f,77.74f), (140.64f,79.09f), (142.28f,81.16f), (142.34f,83.97f), (144.54f,84.23f),
    (145.25f,81.62f), (144.92f,78.67f), (144.4f,75.61f), (144.16f,73.33f), (143.91f,71.42f), (143.91f,71.42f),
    (142.88f,68.61f), (141.49f,65.77f), (140.02f,63.17f), (138.18f,60.6f), (136.01f,59.55f), (138.04f,60.66f),
    (140.15f,63.89f), (141.56f,68.83f), (144.82f,73.16f), (144.55f,78.31f), (144.88f,84.22f), (143.49f,84.57f),
    (143.44f,87.88f), (144.7f,91.47f), (141.7f,94.25f), (141.7f,94.25f), (144.11f,96.13f), (144.91f,95.7f),
    (142.59f,95.37f), (142.21f,93.41f), (143.56f,91.19f), (144.88f,89.18f), (143.71f,87.53f), (143.16f,85.5f),
    (143.31f,85.9f), (143.53f,87.31f), (144.37f,90.89f), (141.37f,90.94f), (144.01f,90.44f), (144.45f,88.49f),
    (139.85f,86.93f), (135.44f,84.72f), (135.44f,84.72f), (135.65f,85.05f), (138.36f,86.35f), (141.93f,86.89f),
    (142.09f,82.28f), (140.74f,78.47f), (139.93f,79.06f), (139.69f,78.64f), (141.36f,79.31f), (142.42f,81.68f),
    (142.7f,84.25f), (144.83f,83.82f), (145.22f,80.95f), (144.79f,77.87f), (144.31f,77.48f), (144.51f,80.68f),
    (144.22f,84.66f), (143.09f,87.56f), (144.78f,91.25f), (144.78f,91.25f), (141.71f,94.25f), (144.08f,96.18f),
    (146.69f,95.6f), (143.78f,95.54f), (142.03f,93.76f), (144.89f,89.78f), (143.27f,87.1f), (141.85f,81.85f),
    (140.72f,78.39f), (138.59f,78.31f), (139.13f,78.53f), (139.15f,78.55f), (139.15f,78.55f), (139.15f,78.55f),
    (137.64f,79.1f), (135.21f,78.94f), (135.99f,79.19f), (138.99f,79.16f), (141.69f,79.5f), (142.46f,82.26f),
    (143.12f,84.46f), (145.09f,83.25f), (145.13f,80.25f), (144.64f,77.2f), (144.25f,75.92f), (144.45f,78.18f),
    (145.01f,83.04f), (142.51f,84.05f), (142.51f,84.05f), (141.26f,80.07f), (140.74f,78.65f), (136.65f,79.92f),
    (134.9f,79.85f), (135.54f,79.93f), (135.54f,79.93f), (135.54f,79.93f), (135.54f,79.93f), (135.54f,79.93f),
    (135.54f,79.93f), (135.54f,79.93f), (135.54f,79.93f), (135.54f,79.93f), (135.54f,79.93f), (135.54f,79.93f),
    (135.54f,79.93f), (135.54f,79.93f), (135.54f,79.93f), (135.54f,79.93f), (135.54f,79.93f), (135.54f,79.93f),
    (135.54f,79.93f), (135.68f,79.62f), (137.57f,77.8f), (139.64f,78.7f), (141.81f,79.84f), (142.3f,84.1f),
    (143.82f,84.57f), (142.83f,86.38f), (144.29f,88.87f), (143.48f,91.05f), (141.13f,90.72f), (142.07f,90.82f),
    (142.07f,90.82f), (142.07f,90.82f), (142.07f,90.82f), (142.07f,90.82f), (142.07f,90.82f), (142.07f,90.82f),
    (142.07f,90.82f), (142.07f,90.82f), (142.07f,90.82f), (142.07f,90.82f), (142.07f,90.82f), (142.07f,90.82f),
    (142.07f,90.82f), (142.07f,90.82f), (142.07f,90.82f), (142.07f,90.82f), (142.07f,90.82f), (142.07f,90.82f),
    (142.07f,90.82f), (142.07f,90.82f), (142.07f,90.82f), (142.07f,90.82f), (142.07f,90.82f), (142.07f,90.82f),
    (142.07f,90.82f), (142.07f,90.82f), (142.07f,90.82f), (142.07f,90.82f), (142.07f,90.82f), (142.07f,90.82f),
    (142.07f,90.82f), (142.07f,90.82f), (142.07f,90.82f), (142.07f,90.82f), (142.07f,90.82f), (142.07f,90.82f),
    (142.07f,90.82f), (142.51f,92.76f), (142.46f,95.34f), (145.89f,95.83f), (145.62f,95.56f), (143.66f,95.55f),
    (142.09f,94.42f), (144.37f,90.09f), (143.47f,87.29f), (143.47f,87.29f), (141.88f,82.22f), (140.74f,78.5f),
    (139.98f,79.05f), (139.4f,78.42f), (140.36f,79.05f), (142.12f,80.44f), (142.29f,83.42f), (144.26f,84.48f),
    (145.25f,82.14f), (144.84f,82.18f), (144.76f,83.18f)
]);
// Bili_Ling on Streets, 21:21 (Satellite X/Z sampled at one second).
CheckCircuit(1800, [
    (142.87f,84.53f), (143.56f,87.75f), (144.63f,89.08f), (143.53f,92.67f), (142.63f,95.53f), (145.53f,95.83f),
    (146.85f,95.63f), (144.75f,95.5f), (142.77f,95.47f), (142.65f,92.04f), (144.74f,88.46f), (144.74f,88.46f),
    (140.18f,87.03f), (138.7f,84.47f), (139.81f,84.79f), (139.99f,87.24f), (143.8f,88.31f), (143.59f,91.08f),
    (138.57f,92.56f), (134.21f,93.75f), (136.03f,93.01f), (139.01f,92.4f), (140.47f,91.94f), (143.25f,90.72f),
    (144.39f,88.34f), (139.34f,86.79f), (135.52f,84.63f), (135.61f,83.9f), (135.7f,84.29f), (136.02f,85.33f),
    (138.1f,86.21f), (138.1f,86.21f), (142.2f,86.96f), (143.71f,84.33f), (143.28f,85.24f), (143.67f,87.98f),
    (144.75f,90.63f), (141.81f,94.25f), (144.14f,96.08f), (146.85f,95.63f), (145.05f,95.49f), (143.09f,95.57f),
    (142.24f,92.8f), (144.93f,89.19f), (141.33f,87.19f), (136.54f,85.34f), (135.65f,83.95f), (135.89f,85.26f),
    (136.7f,85.64f), (136.7f,85.64f), (139.25f,86.6f), (142.39f,85.32f), (141.71f,80.29f), (140.3f,78.98f),
    (139.08f,78.42f), (139.37f,78.69f), (141.85f,79.82f), (142.32f,83.12f), (143.86f,88.21f), (144.22f,90.95f),
    (141.66f,90.81f), (141.58f,90.79f), (141.58f,90.79f), (141.58f,90.79f), (141.58f,90.79f), (141.58f,90.79f),
    (141.58f,90.79f), (142.39f,90.78f), (144.85f,89.84f), (143.99f,87.74f), (142.91f,86.06f), (142.36f,84.17f),
    (142.08f,82.63f), (141.94f,81.09f), (141.63f,79.58f), (140.47f,79.04f), (139.35f,78.69f), (139.2f,78.58f),
    (139.2f,78.58f), (139.2f,78.58f), (140.4f,79.05f), (141.9f,80.06f), (142.38f,84.3f), (143.95f,84.55f),
    (142.77f,85.52f), (143.7f,88.16f), (144.78f,90.65f), (142.76f,91.07f), (141.77f,90.74f), (141.98f,90.73f),
    (141.98f,90.73f), (141.98f,90.73f), (141.98f,90.73f), (141.98f,90.73f), (141.98f,90.73f), (141.98f,90.73f),
    (143.13f,90.47f), (144.9f,89.3f), (142.91f,86.58f), (141.74f,81.16f), (140.72f,78.39f), (138.67f,78.57f),
    (139.92f,78.91f), (142.02f,80.34f), (142.4f,84.32f), (146.16f,83.3f), (149.8f,79.49f), (149.8f,79.49f),
    (156.62f,72.97f), (156.62f,72.97f), (157.97f,70.19f), (159.78f,65.68f), (160.78f,63.17f), (161.61f,61.29f),
    (163.52f,56.38f), (165.53f,51.25f), (166.7f,47.95f), (165.19f,50.05f), (163.95f,52.89f), (162.07f,57.81f),
    (159.96f,63.16f), (158.94f,65.73f), (156.93f,70.81f), (154.82f,75.3f), (151.56f,77.02f), (151.56f,77.02f),
    (148.63f,78.46f), (147.17f,80.16f), (145.09f,83.07f), (143.44f,84.64f), (143.36f,84.65f), (143.36f,84.65f),
    (142.76f,84.12f), (141.73f,81.69f), (140.98f,78.57f), (139.22f,79.11f), (138.96f,78.31f), (139.15f,78.47f),
    (139.15f,78.47f), (139.15f,78.47f), (139.15f,78.47f), (139.15f,78.47f), (139.15f,78.47f), (139.15f,78.47f),
    (139.15f,78.47f), (138.99f,78.42f), (137.75f,77.78f), (137.75f,77.78f), (137.75f,77.78f), (137.75f,77.78f),
    (137.75f,77.78f), (137.75f,77.78f), (137.75f,77.78f), (137.75f,77.78f), (137.75f,77.78f), (136.57f,78.84f),
    (135.17f,79.73f), (135.15f,79.74f), (135.15f,79.74f), (135.15f,79.74f), (135.15f,79.74f), (135.15f,79.74f),
    (135.15f,79.74f), (135.15f,79.74f), (135.15f,79.74f), (135.15f,79.74f), (135.15f,79.74f), (135.15f,79.74f),
    (135.15f,79.74f), (135.15f,79.74f), (135.15f,79.74f), (135.15f,79.74f), (135.15f,79.74f), (135.15f,79.74f),
    (135.15f,79.74f), (135.33f,79.61f), (137.13f,78.19f), (138.6f,78.05f), (139.39f,78.53f), (137.24f,79.14f),
    (135.12f,78.98f), (135.12f,78.98f), (135.03f,79.02f), (135.03f,79.02f), (135.03f,79.02f), (135.03f,79.02f),
    (135.03f,79.02f), (135.45f,79.11f), (138.34f,79.13f), (141.45f,79.24f), (142.38f,82.6f)
]);
for(int t=2100;t<2300;t++) {bot.Position.x=t; Expect(t,null);}
for(int t=2300;t<2530;t++)
{
    bot.Position.x=t%20;
    if(t%35==0) enemy.KnownPlaces.TimeLastKnownUpdated=t;
    Expect(t,null);
}
bot.Mover.Moving = false;
bot.Mover.ActivePath.Status = EBotMoveStatus.Complete;
bot.Position = default;
enemy.KnownPlaces.TimeLastKnownUpdated = 0;
bot.Info.Profile.IsPMC = false;
bot.Info.Profile.WildSpawnType = WildSpawnType.assault;
bot.Decision.CurrentCombatDecision = ECombatDecision.SeekCover;
bot.Cover.CoverInUse = new() { BotInThisCover = true };
enemy.KnownPlaces.BotDistanceFromLastKnown = 214;
Hold(306, 325);
enemy.KnownPlaces.TimeLastKnownUpdated = 325;
Hold(325, 365);
Expect(365, "distant-stale-scav-cover");
enemy.InLineOfSight = true;
Hold(441, 541);
enemy.InLineOfSight = false;
enemy.KnownPlaces.BotDistanceFromLastKnown = 37;
Hold(541, 641);
enemy.KnownPlaces.BotDistanceFromLastKnown = 81;
enemy.KnownPlaces.TimeLastKnownUpdated = 641;
Hold(641,681);
Expect(681,"scav-cover-no-progress");
Expect(682,"scav-contact-exhausted");
enemy.KnownPlaces.TimeLastKnownUpdated = 683;
bot.Decision.CurrentCombatDecision = ECombatDecision.Search;
enemy.KnownPlaces.BotDistanceFromLastKnown = 48;
Hold(683,702);
bot.Position.x += 2f;
Hold(702,722);
Expect(722,"scav-search-no-progress");
enemy.IsVisible = true;
Expect(723,null);
enemy.IsVisible = false;
Hold(724,741);
enemy.Status.ShotAtMeRecently = true;
Hold(741,780);
enemy.Status.ShotAtMeRecently = false;
enemy.Seen = false;
bot.Decision.CurrentCombatDecision = ECombatDecision.SeekCover;
enemy.KnownPlaces.BotDistanceFromLastKnown = 23;
enemy.KnownPlaces.TimeLastKnownUpdated = 780;
Hold(780,839);
enemy.KnownPlaces.BotDistanceFromLastKnown = 32;
enemy.KnownPlaces.TimeLastKnownUpdated = 839;
Hold(839,879);
Expect(879,"scav-cover-no-progress");
// Customs. A regular Scav retreats after a burst. Preserve the nearby contact,
// then require a full quiet window on the new, distant contact.
fixture = new EnemyKnownChecker();
enemy = fixture.Enemy;
bot = enemy.Bot;
bot.GoalEnemy = enemy;
bot.Info.Profile.IsPMC = false;
bot.Info.Profile.WildSpawnType = WildSpawnType.assault;
bot.Decision.CurrentCombatDecision = ECombatDecision.Retreat;
bot.Mover.Moving = true;
bot.Cover.CoverInUse = new() { BotInThisCover = true };
bot.BotOwner.WeaponManager.HaveBullets = false;
enemy.KnownPlaces.BotDistanceFromLastKnown = 12.95f;
Hold(0, 200);
enemy.KnownPlaces.TimeLastKnownUpdated = 200;
enemy.KnownPlaces.BotDistanceFromLastKnown = 50.68f;
Hold(200, 240);
Expect(240, "scav-empty-retreat-stalled");
Expect(241, "scav-contact-exhausted");
enemy.InLineOfSight = true;
Expect(242, null);
enemy.InLineOfSight = false;
Hold(243, 272);
bot.Position.x += 2;
Hold(272, 302);
Expect(302, "scav-empty-retreat-stalled");
enemy.KnownPlaces.TimeLastKnownUpdated = 303;
Hold(303, 342);
enemy.KnownPlaces.LastKnownPlace.Position.z += 4;
Hold(342, 372);
Expect(372, "scav-empty-retreat-stalled");
enemy.KnownPlaces.TimeLastKnownUpdated = 373;
enemy.KnownPlaces.BotDistanceFromLastKnown = 24;
Hold(373, 463);
Expect(463, "scav-empty-retreat-stalled");
enemy.KnownPlaces.TimeLastKnownUpdated = 464;
enemy.KnownPlaces.BotDistanceFromLastKnown = 50;
var scavGear = bot.BotOwner.WeaponManager;
var firearm = (EFT.Player.FirearmController)bot.Player.HandsController;
var secondThreat = new SAIN.Components.BotComponentSpace.Classes.EnemyClasses.TestEnemy();
bot.EnemyController.KnownEnemies = [enemy, secondThreat];
int time = 464;
void Guard(Action<bool> toggle)
{
    toggle(true);
    Hold(time, time+42);
    toggle(false);
    Hold(time+42, time+71);
    time += 71;
}
Guard(on => scavGear.HaveBullets = on);
Guard(on => scavGear.Reloading = on);
Guard(on => scavGear.IsChanging = on);
Guard(on => firearm.NativeReload = on);
Guard(on => firearm.Busy = on);
Guard(on => bot.BotOwner.Medecine.Using = on);
Guard(on => bot.BotOwner.Memory.IsUnderFire = on);
Guard(on => bot.Suppression.IsSuppressed = on);
Guard(on => bot.Medical.TimeSinceShot = on ? 2 : 60);
Guard(on => bot.BotOwner.ShootData.Shooting = on);
Guard(on => bot.Aim.AimStatus = on ? AimStatus.Aiming : AimStatus.NoTarget);
Guard(on => bot.Decision.CurrentSelfDecision = on ? ESelfActionType.FirstAid : ESelfActionType.None);
Guard(on => bot.Decision.CurrentSquadDecision = on ? ESquadDecision.Search : ESquadDecision.None);
Guard(on => bot.SAINLayersActive = !on);
Guard(on => bot.GoalEnemy = on ? secondThreat : enemy);
Guard(on => bot.DoorTactic.Active = on);
Guard(on => bot.Search.SearchActive = on);
Guard(on => enemy.Status.ShotMeRecently = on);
Guard(on => enemy.IsVisible = on);
Guard(on => secondThreat.Status.ShotAtMeRecently = on);
Guard(on => secondThreat.IsVisible = on);
Guard(on => secondThreat.InLineOfSight = on);
Guard(on => bot.Info.Profile.IsPlayerScav = on);
Guard(on => enemy.KnownPlaces.BotDistanceFromLastKnown = on ? float.MaxValue : 50f);
Expect(time, null);
Expect(time+1, "scav-empty-retreat-stalled");
if (GameWorldComponent.Instance.TacticalJournal.Count != 5) throw new Exception("Retreat recovery count differs from releases");
Console.WriteLine("Regular Scav retreat: dry rifle, close contact, new evidence, movement and safety checks passed.");
// Customs, 15:10. Both choices were refused for 35 seconds. The replay
// cannot distinguish a stalled route from a Rat already holding cover.
fixture = new EnemyKnownChecker();
enemy = fixture.Enemy;
bot = enemy.Bot;
bot.Info.Profile.IsPMC = false;
bot.Info.Profile.IsPlayerScav = true;
bot.Info.Profile.WildSpawnType = WildSpawnType.assault;
bot.GoalEnemy = enemy;
bot.Decision.CurrentCombatDecision = ECombatDecision.SeekCover;
enemy.KnownPlaces.BotDistanceFromLastKnown = 48;
bot.Mover.ActivePath = new() {Status = EBotMoveStatus.Moving};
bot.Decision.EnemyDecisions.Refused = bot.Decision.EnemyDecisions.Recent = true;
enemy.KnownPlaces.TimeLastKnownUpdated = 904;
Hold(910,925);
Expect(925, "player-scav-refused-cover-idle");
Expect(926, "player-scav-contact-exhausted");
enemy.KnownPlaces.TimeLastKnownUpdated = 927;
Hold(927,941);
bot.Position.x += 2;
Hold(941,956);
bot.Decision.EnemyDecisions.TacticalDecisionOwnsMovement = true;
Hold(956,1060);
bot.Decision.EnemyDecisions.TacticalDecisionOwnsMovement = false;
bot.Decision.CurrentCombatDecision = ECombatDecision.Freeze;
Hold(1060,1160);
bot.Decision.CurrentCombatDecision = ECombatDecision.SeekCover;
enemy.KnownPlaces.BotDistanceFromLastKnown = 12f;
Hold(1160,1260);
enemy.KnownPlaces.BotDistanceFromLastKnown = 55f;
bot.Decision.EnemyDecisions.Recent = false;
Hold(1260,1360);
bot.Decision.EnemyDecisions.Recent = true;
enemy.InLineOfSight = true;
Hold(1360,1390);
enemy.InLineOfSight = false;
bot.BotOwner.Medecine.Using = true;
Hold(1390,1410);
bot.BotOwner.Medecine.Using = false;
Hold(1410,1425);
Expect(1425, "player-scav-refused-cover-idle");
enemy.IsVisible = true;
Expect(1426,null);
enemy.IsVisible = false;
enemy.KnownPlaces.TimeLastKnownUpdated = 1427;
// Rat defaults disable shifting cover and set the base search delay to 240 s.
// Neither refusal proves that the bot is stuck.
Hold(1427,1441);
bot.Cover.CoverInUse = new() { BotInThisCover = true };
Hold(1441,1690); // Even a stale Moving flag must not interrupt a reached hold.
bot.Cover.CoverInUse = null;
bot.Mover.ActivePath = null;
Hold(1690,1940); // No movement order, still deciding whether to search.
bot.Mover.ActivePath = new() { Status = EBotMoveStatus.Complete };
Hold(1940,1970);
bot.Cover.CoverPoint_MovingTo = new();
bot.Mover.ActivePath.Status = EBotMoveStatus.DoorInteraction;
Hold(1970,2000);
bot.Mover.ActivePath.Status = EBotMoveStatus.Paused;
Hold(2000,2030);
// The cover destination remains pending even though the mover lost its path.
bot.Mover.ActivePath = null;
Hold(2030,2045);
Expect(2045, "player-scav-refused-cover-idle");
Console.WriteLine("Player Scav: reached cover, delayed search, door, pause and stalled movement checks passed.");
fixture = new EnemyKnownChecker();
enemy = fixture.Enemy;
bot = enemy.Bot;
bot.GoalEnemy = enemy;
bot.Decision.CurrentCombatDecision = ECombatDecision.Retreat;
enemy.KnownPlaces.BotDistanceFromLastKnown = 36;
bot.BotOwner.WeaponManager.HaveBullets = false;
bot.BotOwner.WeaponManager.Reloading = true;
Hold(0, 30);
bot.BotOwner.WeaponManager.Reloading = false;
Hold(30, 41);
bot.Position.x = 2;
Hold(41, 52);
bot.BotOwner.Memory.IsUnderFire = true;
Hold(52, 70);
bot.BotOwner.Memory.IsUnderFire = false;
Hold(70, 82);
Expect(82, "pmc-empty-retreat-stalled");
enemy.KnownPlaces.TimeLastKnownUpdated = 83;
bot.Decision.CurrentCombatDecision = ECombatDecision.SeekCover;
bot.BotOwner.WeaponManager.HaveBullets = true;
enemy.KnownPlaces.BotDistanceFromLastKnown = 230;
bot.Mover.ActivePath = new() {Status = EBotMoveStatus.Moving};
Hold(83, 143);
bot.BotOwner.Medecine.Using = true;
Hold(143, 148);
bot.BotOwner.Medecine.Using = false;
Expect(148, "pmc-remote-cover-expired");
fixture = new EnemyKnownChecker();
enemy = fixture.Enemy;
bot = enemy.Bot;
bot.GoalEnemy = enemy;
enemy.IsScavMarksman = enemy.BadRange = enemy.IsVisible = true;
Hold(0, 5);
Expect(5, "marksman-out-of-range");
bot.BotOwner.Memory.IsUnderFire = true;
Hold(6, 12);
bot.BotOwner.Memory.IsUnderFire = false;
bot.BotOwner.WeaponManager.IsChanging = true;
Hold(12, 19);
bot.BotOwner.WeaponManager.IsChanging = false;
Hold(19, 24);
Expect(24, "marksman-out-of-range");
enemy.BadRange = false;
Hold(25, 30);
enemy.IsVisible = false;
bot.Decision.EnemyDecisions.NoRoute = true;
Expect(30, "marksman-post-unreachable");
enemy.Status.ShotAtMeRecently = true;
Expect(31, null);
enemy.Status.ShotAtMeRecently = enemy.IsScavMarksman = false;
Expect(32, null);
Console.WriteLine("Native search release: unreachable cover, deliberate aim, complete path, intentional wait and idle reset passed.");

namespace EFT {
    public class Player {
        public object HandsController = new FirearmController();
        public class FirearmController {
            public bool NativeReload, Busy;
            public bool IsInReloadOperation() => NativeReload;
            public bool IsHandsProcessing() => Busy;
            public bool IsInInteractionStrictCheck() => Busy;
        }
    }
}
public enum WildSpawnType { pmc, assault }
namespace SAIN.SAINComponent.Classes { }
namespace UnityEngine.AI { public enum NavMeshPathStatus { PathInvalid, PathComplete } }
namespace SAIN.Layers.Combat.Solo { public class SearchAction { } }
namespace SAIN.Preset.Shared.Enums {
    public enum ECombatDecision { Search, SeekCover, Freeze, Retreat }
    public enum ESelfActionType { None, FirstAid }
    public enum ESquadDecision { None, Search }
}
namespace SAIN.Models.Enums {
    public enum AimStatus { NoTarget, Aiming }
    public enum EShootReason { None }
    public enum ESearchMove { None, DirectMove, Wait, Advance }
    public enum EBotMoveStatus { None, Moving, Complete, DoorInteraction, Paused }
}
namespace SAIN.Components.BotComponentSpace.Classes.EnemyClasses {
    public class GameWorldComponent {
        public static GameWorldComponent Instance = new();
        public Journal TacticalJournal = new();
        public class Journal {
            public int Count;
            public void Record(TestBot bot,string kind,string stage,string reason,float quiet,string target) {
                if (kind!="scav-retreat" || stage!="released" || quiet<40 || target!=bot.GoalEnemy.EnemyProfileId)
                    throw new Exception("Incorrect retreat record");
                Count++;
            }
        }
    }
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
        public string EnemyProfileId = "test";
        public bool IsScavMarksman, BadRange;
        public bool UnsuitedForPost() => BadRange;
        public object EnemyPlayer = new();
        public TestBot Bot = new();
        public Memory KnownPlaces = new();
        public Threat Status = new();
        public bool IsVisible, InLineOfSight, Seen = true;
        public PathInfo Path = new();
    }
    public class Memory { public Place LastKnownPlace = new(); public float TimeLastKnownUpdated, BotDistanceFromLastKnown; }
    public class Place { public bool HasArrivedPersonal, HasArrivedSquad; public Position Position; }
    public struct Position { public float x,y,z; }
    public class Threat { public bool ShotAtMeRecently, ShotMeRecently; }
    public class PathInfo { public NavMeshPathStatus PathToEnemyStatus; }
    public class TestBot {
        public EFT.Player Player = new();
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
        public bool NoRoute;
        public bool PostUnreachable(TestEnemy e) => NoRoute;
        public bool TacticalDecisionOwnsMovement, Refused, Recent;
        public bool RecentRouteRefusal(float now) => Recent;
        public bool IsNativeFallbackFor(TestEnemy e, float now) => true;
        public bool AllSearchRoutesRefused(TestEnemy e, float stamp) => Refused;
    }
    public class Aim { public AimStatus AimStatus; }
    public class Suppression { public bool IsSuppressed; }
    public class Manual { public EShootReason Reason; }
    public class Gear { public bool HaveBullets = true, Reloading, IsChanging, Using; public Gear Selector => this; public Gear Reload => this; }
    public class Owner { public Gear WeaponManager = new(), Medecine = new(); public Shots ShootData = new(); public Fire Memory = new(); }
    public class Shots { public bool Shooting; }
    public class Fire { public bool IsUnderFire; }
    public class Medical { public float TimeSinceShot = 60; }
    public class Door { public bool Active; }
    public class Enemies { public TestEnemy[] KnownEnemies = []; }
    public class Search { public bool SearchActive; public ESearchMove CurrentState; public TestEnemy SearchTarget; public Finder PathFinder = new(); }
    public class Finder { public Place TargetPlace; }
    public class Mover { public bool Moving; public Route ActivePath; }
    public class Route { public EBotMoveStatus Status; }
    public class Cover { public Spot CoverInUse, CoverPoint_MovingTo; }
    public class Spot { public bool BotInThisCover; }
}
