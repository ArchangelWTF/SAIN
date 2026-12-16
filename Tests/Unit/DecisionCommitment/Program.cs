using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.Decision;
using UnityEngine;

const float TICK = .11f;
int checks = 0;

void Check(bool passes, string name)
{
    checks++;
    if (!passes)
    {
        throw new InvalidOperationException(name);
    }
}

void Tick(SAINDecisionClass bot)
{
    Time.Advance(TICK);
    bot.Manager.ManualUpdate();
}

float TimeToLeave(SAINDecisionClass bot, ECombatDecision from)
{
    float start = Time.time;
    for (int i = 0; i < 40 && bot.CurrentCombatDecision == from; i++)
    {
        Tick(bot);
    }
    return Time.time - start;
}

SAINDecisionClass Begin(ECombatDecision first)
{
    var bot = new SAINDecisionClass();
    bot.EnemyDecisions.Offer = () => first;
    Tick(bot);
    Check(bot.CurrentCombatDecision == first, $"{first} starts");
    return bot;
}

{
    var bot = Begin(ECombatDecision.Freeze);
    bot.EnemyDecisions.Offer = () => ECombatDecision.Search;
    Tick(bot);
    Tick(bot);
    Check(bot.CurrentCombatDecision == ECombatDecision.Freeze, "Two ticks do not change the plan");
    Check(bot.EnemyDecisions.Dropped == 2 && bot.EnemyDecisions.Observed == 1, "A held plan is not reported as accepted");
    Check(bot.Bot.GoalEnemy.Status.NumberOfSearchesStarted == 0, "A held search is not counted");
    bot.EnemyDecisions.Offer = () => ECombatDecision.Freeze;
    Tick(bot);
    bot.EnemyDecisions.Offer = () => ECombatDecision.Search;
    float wait = TimeToLeave(bot, ECombatDecision.Freeze);
    Check(wait is > .5f and < 1f, $"A plan that is asked for tick after tick gets through, after {wait}");
    Check(bot.Bot.GoalEnemy.Status.NumberOfSearchesStarted == 1, "A search is counted once when it starts");

    bot.EnemyDecisions.Offer = () => ECombatDecision.Freeze;
    wait = TimeToLeave(bot, ECombatDecision.Search);
    Check(wait is > 1.4f and < 1.8f, $"Going straight back waits for the full commitment, not {wait}");
}
{
    var bot = Begin(ECombatDecision.Freeze);
    bool other = false;
    bot.EnemyDecisions.Offer = () => (other = !other) ? ECombatDecision.Search : ECombatDecision.Freeze;
    for (int i = 0; i < 40; i++)
    {
        Tick(bot);
    }
    Check(bot.CurrentCombatDecision == ECombatDecision.Freeze, "A rule that flips every tick changes nothing");
}
foreach (
    var (urgent, name) in new (Action<SAINDecisionClass>, string)[]
    {
        (b => b.Bot.Grenade.GrenadeReactionClass.Avoid = true, "grenade"),
        (b => b.DogFightDecision.DogFightActive = true, "dogfight"),
        (b => b.SelfActionDecisions.Selected = ESelfActionType.FirstAid, "healing"),
        (b => b.Bot.EnemyController.Selected = new(), "new enemy"),
        (b => b.Bot.GoalEnemy.IsZombie = true, "zombie"),
        (b => b.EnemyDecisions.Offer = () => ECombatDecision.StandAndShoot, "shot"),
        (b => b.EnemyDecisions.ProposesManeuver = true, "maneuver"),
        (b => b.Bot.Medical.HitByEnemy.TakeCover = true, "distant hit"),
        (b => b.SquadDecisions.Selected = ESquadDecision.CoverSquadThrow, "squad throw"),
        (b => b.EnemyDecisions.Offer = () => ECombatDecision.None, "nothing to do"),
    }
)
{
    var bot = Begin(ECombatDecision.Freeze);
    bot.EnemyDecisions.Offer = () => ECombatDecision.Search;
    urgent(bot);
    Tick(bot);
    Check(bot.Manager.CurrentCombatDecision != ECombatDecision.Freeze || bot.CurrentSelfDecision != ESelfActionType.None, $"{name} is acted on at once");
}
{
    var bot = Begin(ECombatDecision.StandAndShoot);
    bot.EnemyDecisions.Offer = () => ECombatDecision.SeekCover;
    Tick(bot);
    Check(bot.CurrentCombatDecision == ECombatDecision.StandAndShoot, "Leaving a shooting decision waits");
    bot.Bot.BotOwner.Memory.IsUnderFire = true;
    Tick(bot);
    Check(bot.CurrentCombatDecision == ECombatDecision.SeekCover, "Fire on the bot sends it to cover at once");
}
Console.WriteLine($"Passed {checks} decision commitment checks.");
