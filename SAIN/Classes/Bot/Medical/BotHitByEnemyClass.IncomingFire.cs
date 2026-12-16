using System;
using EFT;
using EFT.Ballistics;
using SAIN.Models.Structs;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.SAINComponent.SubComponents.CoverFinder;
using UnityEngine;

namespace SAIN.SAINComponent.Classes;

public partial class BotHitByEnemyClass
{
    private IncomingFireCover _incomingFire;

    internal void ResetIncomingFire()
    {
        _incomingFire = default;
    }

    private static bool _reportedIncomingFireDecisionError;

    public float LastIncomingFireHitTime { get; private set; } = -1f;
    public float LastIncomingFireSelectionTime { get; private set; } = -1f;
    public float LastIncomingFireAcceptedTime { get; private set; } = -1f;
    public string LastIncomingFireShooterId { get; private set; }

    private static bool IncomingFireEnabled
    {
        get
        {
            return SAINPlugin.LoadedPreset.GlobalSettings.General.TacticsForPmcs
                && SAINPlugin.LoadedPreset.GlobalSettings.General.Cover.TakeCoverOnDistantHit;
        }
    }

    public override void ManualUpdate()
    {
        if (_incomingFire.Pending)
        {
            _incomingFire.Expire(Time.time);
            if (!IncomingFireEnabled || !TacticalIntegration.Allows(Bot))
            {
                _incomingFire = default;
            }
        }
    }

    private bool TryRememberDistantHit(DamageInfo hit)
    {
        var settings = SAINPlugin.LoadedPreset.GlobalSettings.General.Cover;
        if (!IncomingFireEnabled || !Player.IsAI || Bot.Info.Profile.WildSpawnType is not (WildSpawnType.pmcUSEC or WildSpawnType.pmcBEAR))
        {
            return false;
        }

        var shooter = hit.Player.iPlayer;
        if (
            !TacticalRoleScope.AllowsOpponent(Bot, shooter)
            || shooter.HealthController?.IsAlive != true
            || shooter.ProfileId == Bot.ProfileId
            || !IncomingFireCover.Qualifies(
                (shooter.Position - Bot.Position).sqrMagnitude,
                settings.DistantHitMinimumDistance,
                hit.DamageType == EDamageType.Bullet,
                hit.DelayedDamage
            )
        )
        {
            return false;
        }
        if (!IsIndependentHostileContact(shooter))
        {
            return false;
        }
        var enemy = Bot.EnemyController.CheckAddEnemy(shooter);
        if (enemy == null || PersonallySpotted(enemy))
        {
            return false;
        }
        float now = Time.time;
        int? recordedSector = null;
        if (!enemy.LastKnownPosition.HasValue)
        {
            Vector3 direction = hit.Direction;
            int? sector = IncomingFireCover.Sector(direction.x, direction.y, direction.z);
            if (!sector.HasValue)
            {
                return false;
            }
            recordedSector = sector;
            float yaw = sector.Value * Mathf.Deg2Rad;
            enemy.KnownPlaces.UpdatePersonalHeardPosition(
                new SAINHearingReport
                {
                    position = Bot.Position + new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw)) * 30f,
                    placeType = EEnemyPlaceType.Injury,
                    soundType = SAINSoundType.Shot,
                    isDanger = true,
                    shallReportToSquad = false,
                },
                now
            );
        }
        LastIncomingFireShooterId = enemy.EnemyProfileId;
        LastIncomingFireHitTime = now;
        _incomingFire.Remember(enemy.EnemyProfileId, now);
        Bot.DiagnosticJournal?.Detail(
            Bot,
            "A15",
            "distant-hit",
            new
            {
                newSector = recordedSector,
                thresholdMetres = settings.DistantHitMinimumDistance,
                previousContactKept = !recordedSector.HasValue,
            },
            enemy.EnemyProfileId
        );
        return true;
    }

    private static bool PersonallySpotted(Enemy enemy)
    {
        return enemy.IsVisible || enemy.KnownPlaces.LastSeenPlace != null;
    }

    private static bool UsableCover(CoverPoint point)
    {
        return point != null && !point.CoverData.IsBad && !point.Spotted;
    }

    private bool IsIndependentHostileContact(IPlayer shooter)
    {
        var group = BotOwner.BotsGroup;
        if (
            shooter == null
            || shooter.ProfileId == Bot.ProfileId
            || group == null
            || group.IsAlly(shooter)
            || Bot.Squad?.Members?.ContainsKey(shooter.ProfileId) == true
        )
        {
            return false;
        }
        var other = shooter.AIData?.BotOwner;
        return other == null || (!ReferenceEquals(group, other.BotsGroup) && !group.Contains(other));
    }

    internal bool TrySelectIncomingFireCover(Enemy enemy, ESquadDecision squadDecision)
    {
        if (!_incomingFire.Pending)
        {
            return false;
        }
        try
        {
            return EvaluateIncomingFireCover(enemy, squadDecision);
        }
        catch (Exception ex)
        {
            _incomingFire = default;
            if (!_reportedIncomingFireDecisionError)
            {
                _reportedIncomingFireDecisionError = true;
                Logger.LogWarning($"Additional cover decision failed. {ex}");
            }
            return false;
        }
    }

    private bool EvaluateIncomingFireCover(Enemy enemy, ESquadDecision squadDecision)
    {
        if (!IncomingFireEnabled || !TacticalIntegration.Allows(Bot))
        {
            _incomingFire = default;
            return false;
        }
        if (enemy == null || enemy.EnemyProfileId != LastIncomingFireShooterId)
        {
            return false;
        }
        if (!TacticalRoleScope.AllowsOpponent(Bot, enemy.EnemyPlayer) || !IsIndependentHostileContact(enemy.EnemyPlayer))
        {
            _incomingFire = default;
            return false;
        }
        if (
            squadDecision != ESquadDecision.None
            && (
                squadDecision is ESquadDecision.Retreat or ESquadDecision.BoundingRetreat
                || enemy.IsZombie
                || !enemy.LastKnownPosition.HasValue
                || enemy.TimeSinceLastKnownUpdated < 0f
                || enemy.TimeSinceLastKnownUpdated > SAINPlugin.LoadedPreset.GlobalSettings.Mind.TacticalContactLifetime
            )
        )
        {
            return false;
        }
        var cover = Bot.Cover;
        if (
            !_incomingFire.WantsCover(
                enemy.EnemyProfileId,
                Time.time,
                PersonallySpotted(enemy),
                cover.CoverInUse?.BotInThisCover == true && UsableCover(cover.CoverInUse)
            )
            || Bot.EnemyController.VisibleEnemies.Count > 0
        )
        {
            return false;
        }
        var weapon = BotOwner.WeaponManager;
        var hands = Player.HandsController;
        if (
            weapon == null
            || !weapon.HaveBullets
            || weapon.Reload.Reloading
            || weapon.Selector.IsChanging
            || weapon.Grenades.ThrowindNow
            || hands == null
            || hands is IMedsController
            || hands.IsInInteractionStrictCheck()
            || BotOwner.Medecine?.Using == true
            || BotOwner.DoorOpener.Interacting
            || Bot.Grenade.GrenadeDangerPoint != null
        )
        {
            return false;
        }
        if (!UsableCover(cover.CoverPoint_MovingTo) && !UsableCover(cover.CoverInUse) && !cover.CoverPoints.Exists(UsableCover))
        {
            return false;
        }
        if (!_incomingFire.Selected)
        {
            LastIncomingFireSelectionTime = Time.time;
            _incomingFire.Selected = true;
            Bot.DiagnosticJournal?.Detail(
                Bot,
                "A15",
                "cover-selected",
                new
                {
                    secondsSinceHit = Time.time - LastIncomingFireHitTime,
                    coverCandidates = cover.CoverPoints.Count,
                    squadDecision = squadDecision.ToString(),
                },
                enemy.EnemyProfileId
            );
        }
        return true;
    }

    internal void RecordIncomingFireDecision(ECombatDecision actual, Enemy enemy)
    {
        if (!_incomingFire.Accepted && actual == ECombatDecision.SeekCover && enemy.EnemyProfileId == LastIncomingFireShooterId)
        {
            LastIncomingFireAcceptedTime = Time.time;
            _incomingFire.Accepted = true;
        }
    }
}
