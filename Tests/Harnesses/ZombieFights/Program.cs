using System;
using SAIN.Layers.Combat.Solo;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

int checks = 0;
void Expect(bool ok, string what)
{
    if (!ok) throw new InvalidOperationException(what);
    checks++;
}

Enemy Zombie(float distance, bool visible = true, float heard = 0) =>
    new() { IsZombie = true, IsVisible = visible, KnownDistance = distance, RealDistance = distance, TimeSinceLastKnownUpdated = heard };
Enemy Shooter(float distance) => new() { Armed = true, IsVisible = true, KnownDistance = distance, RealDistance = distance };
Targets Known(params Enemy[] enemies)
{
    var targets = new Targets();
    targets.KnownEnemies.AddRange(enemies);
    targets.VisibleEnemies.AddRange(enemies);
    return targets;
}

Expect(Known(Zombie(11), Shooter(5)).Close() == null, "a far zombie and an armed enemy are no close zombie");
Expect(Known(Shooter(5), Zombie(9)).Close()?.IsZombie == true, "a visible zombie within reach is a threat");
Expect(Known(Zombie(5, false)).Close() == null && Known(Zombie(3, false, 2)).Close() == null, "an unseen zombie must be near and just heard");
Expect(Known(Zombie(3, false, .5f)).Close() != null, "a zombie heard right beside the bot is a threat");
Expect(Known(new Enemy { IsZombie = true, IsVisible = true, KnownDistance = 2, LastKnownPosition = null }).Close() == null, "no known place, no target");
{
    var held = Zombie(6);
    var other = Zombie(5);
    var targets = Known(held, other);
    Expect(targets.Close() == other, "the closest zombie comes first");
    targets._goalEnemy = held;
    Expect(targets.Close() == held, "the held zombie keeps a margin");
    other.KnownDistance = 4;
    Expect(targets.Close() == other, "a clearly closer zombie takes over");
}
{
    var zombie = Zombie(15);
    var shooter = Shooter(60);
    var targets = Known(zombie, shooter);
    targets._goalEnemy = zombie;
    Expect(targets.Visible() == zombie, "a quiet shooter far off does not distract");
    shooter.Status.ShotAtMeRecently = true;
    Expect(targets.Visible() == shooter, "a shooter that fires at the bot beats a distant zombie");
}

FightZombiesAction Fight(Enemy enemy)
{
    Time.time += 100;
    var fight = new FightZombiesAction(new EFT.BotOwner());
    fight.Bot.GoalEnemy = enemy;
    return fight;
}
string Move(FightZombiesAction fight)
{
    fight.Update(null);
    return fight.Bot.Mover.Last;
}

Expect(Move(Fight(null)) == "stop", "no target, no movement");
Expect(Move(Fight(Zombie(25))) == "stop" && Move(Fight(Zombie(12))) == "stop", "hold ground while it comes");
Expect(Move(Fight(Zombie(8))) == "back", "give ground up close and never advance");
Expect(Move(Fight(Zombie(20, false))) == "stop", "wait for one that just went out of sight");
{
    var hidden = Zombie(20, false);
    hidden.TimeSinceSeen = 7;
    var fight = Fight(hidden);
    Expect(Move(fight) == "hunt", "walk up to one that stays hidden");
    fight.Bot.Position = new(0, 0, 20);
    var mate = new BotDouble { Position = new(0, 0, 40) };
    fight.Bot.Squad.Members["self"] = fight.Bot;
    fight.Bot.Squad.Members["mate"] = mate;
    Expect(Move(fight) == "stop", "the bot in front waits for its squad");
    Time.time += 7;
    Expect(Move(fight) == "stop", "still waiting");
    Time.time += 2;
    Expect(Move(fight) == "hunt", "the wait is bounded");
    mate.Position = new(0, 0, 26);
    Expect(Move(fight) == "hunt", "a squad that keeps up goes together");
    mate.Position = new(0, 0, 40);
    Expect(Move(fight) == "stop", "a new gap starts a new wait");
    mate.IsDead = true;
    Expect(Move(fight) == "hunt", "a dead mate is not waited for");
}
{
    var fight = Fight(Zombie(12));
    fight.OnSteeringTicked();
    Expect(fight.Bot.Shots == 1 && fight.Bot.Steering.Looked, "shoot while holding and watch the last known place");
    fight.Stop();
    Expect(fight.Bot.Mover.DogFight.Reset, "stopping clears the back off state");
}
Console.WriteLine($"Zombie fights: {checks} checks passed");
