using DrakiaXYZ.BigBrain.Brains;
using EFT;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;

namespace SAIN.Layers.Combat.Solo;

internal class FreezeAction(BotOwner bot) : BotAction(bot, nameof(FreezeAction)), IBotAction
{
    public override void Update(CustomLayer.ActionData data)
    {
        if (Bot.Decision.CurrentSquadDecision == ESquadDecision.CoverSquadThrow)
        {
            Bot.Squad.SquadInfo?.CoordinatedThrow.Holding(Bot);
            return;
        }

        Bot.DoorTactic?.TickRecovery(ECombatDecision.Freeze);
        Enemy Enemy = Bot.GoalEnemy;
        if (Bot.ContactMotion?.TickCover(Enemy) == true)
        {
            return;
        }

        Bot.Mover.Pose.SetPoseToCover(Enemy);
    }

    public override void OnSteeringTicked()
    {
        var enemy = Bot.GoalEnemy;
        if (enemy == null || enemy.IsVisible)
        {
            base.OnSteeringTicked();
            return;
        }

        if (TryShootAnyTarget(enemy))
        {
            return;
        }

        if (Bot.Decision.CurrentSquadDecision == ESquadDecision.CoverSquadThrow)
        {
            Bot.Steering.SteerByPriority(enemy);
            return;
        }

        if ((Bot.Decision.EnemyDecisions.LossWatchPoint ?? Bot.AfterContact.CombatSupportLook) is { } threat)
        {
            Bot.Steering.LookToPoint(threat);
            return;
        }

        if (Bot.ContactMotion?.CoverLookPoint is { } look)
        {
            Bot.Steering.LookToPoint(look);
        }
        else if (Bot.ContactMotion?.OwnsCoverAction == true || Bot.ActiveContactMotion()?.WatchApproach(enemy) != true)
        {
            Bot.Steering.SteerByPriority(enemy);
        }
    }

    public override void Stop()
    {
        Bot.ContactMotion?.EndCover("freeze-ended");
        base.Stop();
    }

    public override void Start()
    {
        base.Start();
        Bot.Mover.Stop();
    }
}
