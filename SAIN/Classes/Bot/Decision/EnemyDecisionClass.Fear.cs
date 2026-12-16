using SAIN.Components;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.Decision;

public partial class EnemyDecisionClass
{
    private double ReadFear(Enemy enemy, double health, bool outnumbered)
    {
        var settings = GlobalSettings.General.TacticalFear;
        if (enemy == null || settings?.Enabled != true)
        {
            return 0;
        }

        var history = GameWorldComponent.Instance?.FearHistory;
        var pos = Bot.Position;
        var now = Time.timeAsDouble;
        bool loss =
            history?.SawGroupLoss(BotOwner.BotsGroup, new System.Numerics.Vector3(pos.x, pos.y, pos.z), now, settings.DeathMemory) == true;
        return CombatFear.Level(
            settings,
            Bot.Info.Personality,
            health,
            loss,
            outnumbered,
            Bot.Suppression.IsHeavySuppressed,
            history?.PlayerStreak(!enemy.IsAI, now) ?? 0
        );
    }
}
