using System;
using System.Reflection;
using SAIN;
using SAIN.Components;
using SAIN.SAINComponent.Classes.Decision;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.Classes.Tactics.Contact;

namespace PortBaseline;

// Use the PMC's real contact and equipment, with a separate decision object so the scripted
// histories cannot affect the live bot, its ranking cache, HORIZON or Satellite.
internal static class DevOutcomeScoringTrial
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly Type Decision = typeof(EnemyDecisionClass);
    private static readonly MethodInfo Score = Decision.GetMethod("ScoreOutcomes", Members);
    private static readonly MethodInfo State = Decision.GetMethod("OutcomeState", Members);
    private static readonly MethodInfo Capture = Decision.GetMethod("CaptureCombatContact", Members);

    internal static bool TrySample(BotComponent bot, Enemy enemy, Action<string,string,object> record)
    {
        if (Score == null || !enemy.EnemyKnown || !enemy.LastKnownPosition.HasValue
            || bot.GoalEnemy != enemy || bot.Suppression.IsSuppressed) return false;
        var decision = new EnemyDecisionClass(bot);
        var context = Capture.Invoke(decision, new object[] { enemy, bot.EnemyController.KnownEnemies,
            bot.Info.PersonalitySettings.General.GetContactTacticAggression(bot.Info.Personality) });
        var health = (double)context.GetType().GetField("Health", Members).GetValue(context);
        var ammo = (double)context.GetType().GetField("Ammo", Members).GetValue(context);
        if (health < 1 || ammo < .25) return false;
        var live = (OutcomeFrame)State.Invoke(decision, new object[] { enemy });
        if (!live.HasContact || live.ContactAge >= live.ContactLifetime) return false;

        var history = (TacticalOutcomes)Decision.GetField("_outcomes", Members).GetValue(decision);
        var config = new OutcomeConfig();
        var rankType = Score.GetParameters()[0].ParameterType;
        var add = rankType.GetMethod("Add", Members);
        var read = rankType.GetMethod("Score", Members);
        (double score, string best) Evaluate(bool urgent)
        {
            object rank = Activator.CreateInstance(rankType, true);
            add.Invoke(rank, new object[] { CombatTactic.Push, 50d });
            add.Invoke(rank, new object[] { CombatTactic.Hold, 45d });
            Score.Invoke(decision, new[] { rank, enemy, context, (object)urgent });
            return ((double)read.Invoke(rank, new object[]{CombatTactic.Push}),
                rankType.GetProperty("Item", Members).GetValue(rank, new object[]{0}).ToString());
        }
        OutcomeFrame Sample(double time, bool owned, bool retreat = false) => new()
        {
            Now=time, Target=live.Target, Instance=live.Instance, Action="Push", Owned=owned,
            Origin=live.Origin, Known=live.Known, Destination=live.Known, HasDestination=true,
            HasContact=true, ContactAge=live.ContactAge, ContactLifetime=live.ContactLifetime,
            Visible=live.Visible, Hurt=live.Hurt, Health=retreat ? .8 : 1, ForcedRetreat=retreat
        };
        void Setback(double time)
        {
            history.Observe(Sample(time, true), config);
            history.Hit(time+.05,live.Target,live.Instance,20);
            history.Observe(Sample(time+.1, false, true), config);
        }
        double start = live.Now - 2;
        var none = Evaluate(false);
        Setback(start);
        var one = Evaluate(false);
        for (int i=2; i<=9; i++) history.Observe(Sample(start+i*.1,false),config);
        Setback(start+1);
        var two = Evaluate(false);
        var urgent = Evaluate(true);
        record("lot2-outcome-scoring", bot.ProfileId, new { target=enemy.EnemyProfileId,
            controlledHistory=true, liveContact=live.HasContact, history=history.HistoryCount,
            noResult=none.score, oneResult=one.score, twoResults=two.score, urgent=urgent.score,
            before=none.best, after=two.best, urgentChoice=urgent.best, health, ammo });
        return true;
    }
}
