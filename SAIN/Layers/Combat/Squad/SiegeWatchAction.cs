using DrakiaXYZ.BigBrain.Brains;
using EFT;
using SAIN.Preset.Shared.Enums;

namespace SAIN.Layers.Combat.Squad;

internal sealed class SiegeWatchAction(BotOwner owner) : BotAction(owner, nameof(SiegeWatchAction)), IBotAction
{
    private float? _speedBeforeWatch;

    public override void Start()
    {
        base.Start();
        if (Bot.Decision.CurrentSquadDecision == ESquadDecision.WatchBuildingExit
            && Bot.Squad.SquadInfo?.Siege.Watch(Bot, out _) == true)
        {
            _speedBeforeWatch = Bot.PlayerComponent.CharacterController.TargetMoveSpeed;
            Bot.Mover.StopForSiege();
            Bot.Mover.SetTargetMoveSpeed(0f);
        }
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
        if (_speedBeforeWatch is float speed && Bot.PlayerComponent.CharacterController.TargetMoveSpeed == 0f)
        {
            Bot.Mover.SetTargetMoveSpeed(speed);
        }
        _speedBeforeWatch = null;
        Bot.Squad.SquadInfo?.Siege.Stopped(Bot, Bot.Decision.CurrentSquadDecision == ESquadDecision.WatchBuildingExit);
        base.Stop();
    }
}
