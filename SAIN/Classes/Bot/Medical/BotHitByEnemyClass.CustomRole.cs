using EFT;
using EFT.Ballistics;
using SAIN.Models.Structs;
using SAIN.Preset;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

namespace SAIN.SAINComponent.Classes;

public partial class BotHitByEnemyClass
{
    public int CustomRoleInjuryCount { get; private set; }

    // R_F's SAIN zzap injury response, as scoped to registered custom roles by COMET.
    private void ObserveCustomRoleInjury(DamageInfo damage)
    {
        if (
            !SAINPlugin.LoadedPreset.GlobalSettings.Mind.CustomRoleInjuryReports
            || !TacticalRoleScope.AllowsCustomRole(Bot, damage.Player?.iPlayer)
            || !BotTypeDefinitions.BotTypes.TryGetValue(Bot.Info.Profile.WildSpawnType, out var type)
            || !(type.BrainsToApply is { Count: > 0 } || !string.IsNullOrEmpty(type.BaseBrain))
        )
        {
            return;
        }

        var shooter = damage.Player?.iPlayer;
        if (shooter?.HealthController?.IsAlive != true)
        {
            return;
        }

        var enemy = Bot.EnemyController.CheckAddEnemy(shooter);
        if (enemy == null)
        {
            var group = BotOwner.BotsGroup;
            if (group == null || group.Enemies.ContainsKey(shooter) || group.IsAlly(shooter) || !group.IsPlayerEnemy(shooter))
            {
                return;
            }
            group.AddEnemy(shooter, EBotEnemyCause.checkAddTODO);
            enemy = Bot.EnemyController.CheckAddEnemy(shooter);
            if (enemy == null)
            {
                return;
            }
        }

        var position = shooter.Position;
        var report = new SAINHearingReport
        {
            position = position,
            soundType = SAINSoundType.Shot,
            placeType = EEnemyPlaceType.Injury,
            isDanger = true,
            shallReportToSquad = false,
        };
        enemy.KnownPlaces.UpdatePersonalHeardPosition(report, Time.time);
        Bot.Memory.SetUnderFire(enemy, position);
        CustomRoleInjuryCount++;
        var journal = SAIN.Components.GameWorldComponent.Instance?.TacticalJournal;
        if (journal?.WritesDebug == true)
        {
            journal.Detail(
                Bot,
                "P07",
                "injury-contact",
                new
                {
                    reportedUnderFire = true,
                    reports = CustomRoleInjuryCount,
                    position.x,
                    position.y,
                    position.z,
                },
                shooter.ProfileId
            );
        }
    }
}
