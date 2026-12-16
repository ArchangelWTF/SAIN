using System;
using EFT.Ballistics;
using SAIN.Components;
using SAIN.SAINComponent.Classes.EnemyClasses;

namespace SAIN.SAINComponent.Classes;

public partial class BotHitByEnemyClass : BotBase
{
    public Enemy EnemyWhoLastShotMe { get; private set; }
    private static bool _reportedImpactError;

    public BotHitByEnemyClass(BotComponent bot)
        : base(bot) { }

    public override void Init()
    {
        Bot.EnemyController.Events.OnEnemyRemoved += clearEnemy;
        base.Init();
    }

    public void GetHit(DamageInfo DamageInfo, EBodyPart bodyPart, float floatVal)
    {
        var player = DamageInfo.Player?.iPlayer;
        var journal = GameWorldComponent.Instance?.TacticalJournal;
        if (journal?.Recording == true)
        {
            journal.Record(
                Bot,
                "combat",
                "hit",
                bodyPart.ToString(),
                floatVal,
                player?.ProfileId ?? "",
                data: journal.WritesDebug
                    ? new
                    {
                        damageType = DamageInfo.DamageType.ToString(),
                        weapon = DamageInfo.Weapon?.Id.ToString(),
                        damage = DamageInfo.Damage,
                    }
                    : null
            );
        }
        if (player == null)
        {
            return;
        }
        try
        {
            if (TacticalIntegration.Allows(Bot) && !TryRememberDistantHit(DamageInfo))
            {
                ObserveCustomRoleInjury(DamageInfo);
            }
        }
        catch (Exception ex)
        {
            if (!_reportedImpactError)
            {
                _reportedImpactError = true;
                Logger.LogWarning($"Additional injury response failed. {ex}");
            }
        }
        Enemy enemy = Bot.EnemyController.GetEnemy(player.ProfileId, true);
        if (enemy == null)
        {
            return;
        }
        EnemyWhoLastShotMe = enemy;
        enemy.Status.GetHit(DamageInfo);
    }

    private void clearEnemy(string profileId, Enemy enemy)
    {
        _incomingFire.Forget(profileId);
        if (enemy == EnemyWhoLastShotMe)
        {
            EnemyWhoLastShotMe = null;
        }
    }

    public override void Dispose()
    {
        Bot.EnemyController.Events.OnEnemyRemoved -= clearEnemy;
        base.Dispose();
    }
}
