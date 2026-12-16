using DrakiaXYZ.BigBrain.Brains;
using EFT;
using SAIN.Models.Enums;

namespace SAIN.Layers;

// Below post-combat medical recovery (21), above ORBIT travel/looting (19).
public sealed class MagazineRecoveryLayer : SAINLayer
{
    public const string Name = "Recover magazine";

    public MagazineRecoveryLayer(BotOwner owner, int priority)
        : base(owner, priority, Name, ESAINLayer.Squad) { }

    public override bool IsActive()
    {
        bool active = GetBotComponent() && Bot.Info?.WeaponInfo?.DiscardedMagazine?.CanRecover() == true;
        CheckActiveChanged(active);
        return active;
    }

    public override Action GetNextAction()
    {
        return new(typeof(MagazineRecoveryAction), "Recover discarded magazine");
    }

    public override bool IsCurrentActionEnding()
    {
        return false;
    }
}

public sealed class MagazineRecoveryAction : BotAction
{
    public MagazineRecoveryAction(BotOwner owner)
        : base(owner, nameof(MagazineRecoveryAction)) { }

    public override void Start()
    {
        base.Start();
        Bot?.Info?.WeaponInfo?.DiscardedMagazine?.Execute();
    }

    public override void Update(CustomLayer.ActionData data)
    {
        Bot?.Info?.WeaponInfo?.DiscardedMagazine?.Execute();
    }

    public override void Stop()
    {
        Bot?.Info?.WeaponInfo?.DiscardedMagazine?.Stop();
        base.Stop();
    }

    public override void OnSteeringTicked()
    {
        if (Bot?.Info?.WeaponInfo?.DiscardedMagazine?.Steer() != true)
        {
            Bot?.Steering.SteerByPriority(Bot.GoalEnemy);
        }
    }
}
