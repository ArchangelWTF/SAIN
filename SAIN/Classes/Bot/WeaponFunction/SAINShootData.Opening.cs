using System.Runtime.CompilerServices;
using EFT;
using EFT.InventoryLogic;
using SAIN;
using SAIN.Components;
using SAIN.Components.PlayerComponentSpace;
using SAIN.Models.Enums;
using SAIN.SAINComponent.Classes;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

namespace SAIN.SAINComponent.Classes;

public partial class SAINShootData
{
    private sealed class OpeningAim(Weapon weapon, OpeningShot shot)
    {
        internal readonly Weapon Weapon = weapon;
        internal readonly OpeningShot Shot = shot;
        internal int AimFrame = -1;
        internal bool Repeatable;
        internal float VisibleSince;
    }

    // SAIN creates a separate Enemy for each observer. Once forgotten/disposed, the
    // contact and its one-shot state are collected together, including across raids.
    private readonly ConditionalWeakTable<Enemy, OpeningAim> _openingShots = new();

    private static bool AllowsOpeningTarget(BotComponent b, Enemy enemy)
    {
        if (b == null || enemy == null || string.IsNullOrEmpty(enemy.EnemyProfileId))
        {
            return false;
        }
        if (enemy.EnemyProfileId == b.ProfileId)
        {
            return false;
        }
        if (b.Squad?.Members?.ContainsKey(enemy.EnemyProfileId) == true)
        {
            return false;
        }
        var group = b.BotOwner?.BotsGroup;
        var other = enemy.EnemyPlayer?.AIData?.BotOwner;
        return group == null || other == null || !ReferenceEquals(group, other.BotsGroup) && !group.Contains(other);
    }

    private bool OpeningAimPoint(Enemy enemy, ref Vector3? __result)
    {
        if (enemy == null || !enemy.IsAI)
        {
            return false;
        }
        var now = Time.time;
        var bot = enemy.Bot;
        _openingShots.TryGetValue(enemy, out var aim);
        bool special = enemy.IsScavMarksman && bot.Info.Profile.IsPMC;
        if (aim?.Shot.Finished == true && !special)
        {
            return false;
        }
        if (
            aim == null
            && (
                !__result.HasValue
                || !enemy.Seen
                || bot.BotOwner.ShootData.Shooting
                || !special && (now - enemy.Vision.TimeFirstSeen > OpeningShot.FreshSeconds || enemy.EnemyInfo.PersonalLastShootTime >= 0f)
            )
        )
        {
            return false;
        }

        var weapon = bot.Player.HandsController?.Item as Weapon;
        bool eligible =
            __result.HasValue
            && enemy.IsVisible
            && enemy.CanShoot
            && weapon != null
            && (aim == null || ReferenceEquals(weapon, aim.Weapon))
            && IsOpeningOpportunity(bot, enemy, weapon);
        var sightStart = enemy.Vision.VisibleStartTime;
        if (aim != null && !aim.Shot.Continue(now, sightStart, eligible))
        {
            if (!aim.Repeatable)
            {
                return false;
            }
            _openingShots.Remove(enemy);
            if (!eligible || bot.BotOwner.ShootData.Shooting)
            {
                return false;
            }
            // Do not leak an immediate native shot on the first frame after reacquisition.
            if (aim.VisibleSince == sightStart)
            {
                return false; // Normal native timeout.
            }
            aim = null;
        }
        if (!eligible)
        {
            return false;
        }

        var global = SAINPlugin.LoadedPreset.GlobalSettings.Aiming.AimTarget;
        if (aim == null)
        {
            var preset = bot.Info.FileSettings.Aiming;
            var weights = preset.OverrideAimTargetWeights ? preset.AimTargetWeights : global.Weights;
            bool allowHead =
                special || global.Enabled && preset.AimForHead && weights.Head > 0 && enemy.RealDistance >= global.CloseRangeTorsoDistance;
            bool exposed =
                allowHead
                && enemy.Vision.EnemyParts.Parts.TryGetValue(EBodyPart.Head, out var part)
                && part.CanBeSeen
                && part.ShootPoint.HasValue;
            bool head = special
                ? MarksmanRules.PreferHead(Random.value, exposed)
                : exposed && MyExtensions.RandomBool(preset.AimForHeadChance);
            aim = new OpeningAim(weapon, new OpeningShot(now, sightStart, head, enemy.RealDistance))
            {
                Repeatable = special,
                VisibleSince = sightStart,
            };
            _openingShots.Add(enemy, aim);
            if (special)
            {
                bot.DiagnosticJournal?.Detail(
                    bot,
                    "X-OPEN",
                    "prepared",
                    new
                    {
                        marksman = true,
                        actor = "PMC",
                        errorScale = MarksmanRules.OpeningErrorScale,
                        exposed,
                        head,
                        distance = enemy.RealDistance,
                        settleSeconds = aim.Shot.SettleSeconds,
                    },
                    enemy.EnemyProfileId
                );
            }
        }
        if (aim.Shot.Head)
        {
            if (
                !enemy.Vision.EnemyParts.Parts.TryGetValue(EBodyPart.Head, out var head)
                || !head.CanBeSeen
                || head.ShootPoint is not Vector3 shootPoint
            )
            {
                aim.Shot.Finish();
                if (aim.Repeatable)
                {
                    _openingShots.Remove(enemy);
                }
                return false;
            }
            __result = Vector3.Lerp(head.Transform.position, shootPoint, MarksmanRules.OpeningError(global.AimPointSpread, aim.Repeatable));
        }
        aim.AimFrame = Time.frameCount;
        return aim.Repeatable;
    }

    private bool IsOpeningOpportunity(BotComponent bot, Enemy enemy, Weapon weapon)
    {
        if (
            !GlobalSettings.General.TacticalOpeningShot
            || !TacticalRoleScope.Supports(bot)
            || !TacticalIntegration.Allows(bot)
            || !bot.Info.Profile.IsPMC
            || !bot.Player.IsAI
            || bot.GameEnding
            || bot.IsDead
            || !bot.BotActive
            || !bot.SAINLayersActive
            || !ReferenceEquals(bot.GoalEnemy, enemy)
            || bot.ManualShoot.Reason != EShootReason.None
            || !AllowsOpeningTarget(bot, enemy)
            || bot.BotOwner.WeaponManager.UnderbarrelLauncherController.IsActive
            || weapon.SelectedFireMode
                is not (Weapon.EFireMode.single or Weapon.EFireMode.fullauto or Weapon.EFireMode.semiauto or Weapon.EFireMode.doubleaction)
            || weapon.WeapClass == "grenadeLauncher"
        )
        {
            return false;
        }

        bool pressure =
            bot.BotOwner.Memory.IsUnderFire
            || bot.Suppression.IsSuppressed
            || enemy.Status.ShotAtMeRecently
            || enemy.Status.ShotMeRecently
            || bot.EnemyController.VisibleEnemies.Count > 1
            || bot.Player.IsSprintEnabled
            || (bot.Medical.TimeLastShot > 0f && bot.Medical.TimeSinceShot < 3f);
        if (enemy.IsScavMarksman)
        {
            // Check the reciprocal EFT contact, never assume that looking away means unaware.
            var observer = enemy.EnemyPlayerComponent.BotOwner;
            if (observer?.EnemiesController?.EnemyInfos == null || observer.Memory == null)
            {
                return false;
            }
            observer.EnemiesController.EnemyInfos.TryGetValue(bot.Player, out var info);
            return MarksmanRules.Unseen(
                info?.HaveSeenPersonal == true,
                info?.IsVisible == true,
                observer.Memory.GoalEnemy?.Person?.ProfileId == bot.ProfileId,
                pressure
            );
        }
        var toBot = bot.Position - enemy.EnemyPosition;
        toBot.y = 0f;
        var look = enemy.EnemyTransform.LookDirection;
        look.y = 0f;
        if (toBot.sqrMagnitude < .001f || look.sqrMagnitude < .001f)
        {
            return false;
        }
        return OpeningShot.LowThreat(Vector3.Dot(toBot.normalized, look.normalized), pressure);
    }

    private void OpeningTrigger(Enemy Enemy, BotComponent bot, ref bool AimComplete)
    {
        if (
            !Enemy.IsAI
            || !_openingShots.TryGetValue(Enemy, out var aim)
            || aim.Shot.Finished
            || aim.AimFrame != Time.frameCount
            || bot.BotOwner.ShootData.Shooting
        )
        {
            return;
        }
        // Use the same look direction and ballistic aim point as SAIN, with a narrower
        // tolerance for this opening. Timeout always returns control to native shooting.
        var toAim = bot.BotOwner.AimingManager.CurrentAiming.EndTargetPoint - bot.Transform.WeaponData.WeaponRoot;
        var look = bot.PlayerComponent.CharacterController.CurrentControlLookDirection;
        bool aligned = AimComplete && Vector3.Dot(look, toAim.normalized) >= .997f;
        AimComplete = aim.Shot.AllowTrigger(Time.time, AimComplete, aligned);
    }

    internal void OpeningObservedShot(IWeapon weapon)
    {
        var bot = Bot;
        var target = bot?.Shoot?.LastShotEnemy;
        if (
            bot == null
            || target == null
            || !target.IsAI
            || !_openingShots.TryGetValue(target, out var aim)
            || aim.Shot.Finished
            || !ReferenceEquals(aim.Weapon, weapon)
            || bot.ManualShoot.Reason != EShootReason.None
            || !bot.BotOwner.ShootData.Shooting
            || !aim.Shot.ObserveShot(bot.BotOwner.ShootData.LastTriggerPressd)
        )
        {
            return;
        }
        if (aim.Repeatable)
        {
            _openingShots.Remove(target);
        }
        bot.Shoot.EndShoot();
        bot.OnTacticalManeuver("X-OPEN", "opening shot fired");
        if (Logger.InfoEnabled)
        {
            Logger.LogInfo(
                $"Opening shot {bot.ProfileId} -> {target.EnemyProfileId}, aim={(aim.Shot.Head ? "head" : "SAIN")}, settle target={aim.Shot.SettleSeconds:F2}s"
            );
        }
        bot.DiagnosticJournal?.Detail(
            bot,
            "X-OPEN",
            "fired",
            new
            {
                aim = aim.Shot.Head ? "head" : "SAIN",
                settleSeconds = aim.Shot.SettleSeconds,
                distance = target.RealDistance,
                marksman = aim.Repeatable,
                errorScale = MarksmanRules.OpeningError(1f, aim.Repeatable),
            },
            target.EnemyProfileId
        );
    }
}
