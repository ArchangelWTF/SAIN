using System.Text;
using DrakiaXYZ.BigBrain.Brains;
using EFT;
using SAIN.SAINComponent.Classes.EnemyClasses;

namespace SAIN.Layers.Combat.Solo;

internal class SquadCombatAction(BotOwner bot) : BotAction(bot, nameof(SquadCombatAction)), IBotAction
{
    public override void Update(CustomLayer.ActionData data)
    {
        Bot.SquadCombat.Tick();
    }

    public override void OnSteeringTicked()
    {
        Enemy enemy = Bot.GoalEnemy;
        if (
            (
                Bot.SquadCombat.Mode != SAIN.SAINComponent.Classes.Tactics.SquadCombatClass.EMode.ManeuverFire
                || Bot.SquadCombat.ManeuverMaySuppress(out _)
            ) && TryShootAnyTarget(enemy)
        )
        {
            Bot.Steering.SteerByPriority(enemy, false);
            return;
        }

        // squad maneuver base of fire: suppress his last known spot unless the flanker is near the line
        if (
            Bot.SquadCombat.Mode == SAIN.SAINComponent.Classes.Tactics.SquadCombatClass.EMode.ManeuverFire
            && Bot.SquadCombat.ManeuverMaySuppress(out _)
            && Bot.Suppression.TrySuppressAnyEnemy(enemy, Bot.EnemyController.KnownEnemies)
        )
        {
            return;
        }

        var look = Bot.SquadCombat.LookTarget;
        if (look != null)
        {
            Bot.Steering.LookToPoint(look.Value);
            return;
        }

        Bot.Steering.SteerByPriority(enemy);
    }

    public override void BuildDebugText(StringBuilder stringBuilder)
    {
        stringBuilder.AppendLine($"Squad Combat: mode={Bot.SquadCombat.Mode}");
        base.BuildDebugText(stringBuilder);
    }

    public override void Stop()
    {
        base.Stop();
        Bot.SquadCombat.OnActionStopped();
    }
}
