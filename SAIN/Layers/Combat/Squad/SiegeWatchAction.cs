using DrakiaXYZ.BigBrain.Brains;
using EFT;
using SAIN.Preset.Shared.Enums;

namespace SAIN.Layers.Combat.Squad;

internal sealed class SiegeWatchAction(BotOwner owner) : BotAction(owner, nameof(SiegeWatchAction)), IBotAction
{
    public override void Start()
    {
        base.Start();
        Bot.Mover.Stop();
    }

    public override void Update(CustomLayer.ActionData data)
    {
        Bot.Squad.SquadInfo?.Siege.Watch(Bot, out _);
    }

    public override void OnSteeringTicked()
    {
        if (Bot.Squad.SquadInfo?.Siege.Watch(Bot, out var point) == true)
        {
            Bot.Steering.LookToPoint(point);
        }
        else
        {
            base.OnSteeringTicked();
        }
    }

    public override void Stop()
    {
        Bot.Squad.SquadInfo?.Siege.Stopped(Bot, Bot.Decision.CurrentSquadDecision == ESquadDecision.WatchBuildingExit);
        base.Stop();
    }
}
