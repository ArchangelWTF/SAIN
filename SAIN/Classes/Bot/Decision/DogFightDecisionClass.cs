using SAIN.Components;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.Decision;

public class DogFightDecisionClass : BotBase
{
    public bool DogFightActive
    {
        get { return _lastDogFightTarget != null; }
    }

    public DogFightDecisionClass(BotComponent bot)
        : base(bot) { }

    public override void Init()
    {
        Bot.EnemyController.Events.OnEnemyRemoved += checkClear;
        base.Init();
    }

    public override void Dispose()
    {
        Bot.EnemyController.Events.OnEnemyRemoved -= checkClear;
        base.Dispose();
    }

    public bool CheckShallDogFight(EnemyList KnownEnemies, out Enemy result)
    {
        BotWeaponManager weaponManager = BotOwner?.WeaponManager;
        if (weaponManager == null || !weaponManager.HaveBullets || weaponManager.Reload.Reloading)
        {
            _lastDogFightTarget = null;
            result = null;
            return false;
        }

        var decision = Bot.Decision.CurrentCombatDecision;
        switch (decision)
        {
            case ECombatDecision.RushEnemy:
                result = null;
                return false;

            case ECombatDecision.Retreat:
            case ECombatDecision.SeekCover:
                if (decision == ECombatDecision.SeekCover && !Bot.Cover.SprintingToCover)
                {
                    break;
                }

                if (Bot.Decision.SelfActionDecisions.LowOnAmmo(0.3f))
                {
                    result = null;
                    return false;
                }

                break;

            default:
                break;
        }

        if (!KnownEnemies.Contains(_lastDogFightTarget))
        {
            _lastDogFightTarget = null;
        }

        if (_lastDogFightTarget != null)
        {
            if (ShallDogfightEnemy(_lastDogFightTarget))
            {
                if (KnownEnemies.Count > 1 && Time.time >= _nextHeldTargetReview && SupportsCloseTargetReview())
                {
                    _nextHeldTargetReview = Time.time + .25f;
                    _lastDogFightTarget = FindCloserVisibleEnemy(KnownEnemies, _lastDogFightTarget);
                }

                result = _lastDogFightTarget;
                return true;
            }

            if (shallClearDogfightTarget(_lastDogFightTarget))
            {
                _lastDogFightTarget = null;
            }
        }

        if (_changeDFTargetTime < Time.time)
        {
            _changeDFTargetTime = Time.time + (Bot.GoalEnemy?.IsVisible == true && SupportsCloseTargetReview() ? .1f : .5f);
            KnownEnemies.Sort((x, y) => x.Path.PathLength.CompareTo(y.Path.PathLength));
            for (int i = 0; i < KnownEnemies.Count; i++)
            {
                Enemy enemy = KnownEnemies[i];
                if (ShallDogfightEnemy(enemy))
                {
                    _lastDogFightTarget = enemy;
                    result = enemy;
                    return true;
                }
            }
        }

        result = _lastDogFightTarget;
        return _lastDogFightTarget != null;
    }

    private float _nextHeldTargetReview;

    private bool SupportsCloseTargetReview()
    {
        return TacticalRoleScope.Supports(Bot) && TacticalIntegration.Allows(Bot);
    }

    private Enemy FindCloserVisibleEnemy(EnemyList known, Enemy current)
    {
        float limit = current.Path.PathLength * .6f;
        Enemy closest = current;
        foreach (var other in known)
        {
            if (
                other == null
                || ReferenceEquals(other, current)
                || !other.IsVisible
                || !(other.Path.PathLength < limit)
                || !ShallDogfightEnemy(other)
            )
            {
                continue;
            }

            closest = other;
            limit = other.Path.PathLength;
        }

        return closest;
    }

    private bool ShallDogfightEnemy(Enemy enemy)
    {
        return enemy.EnemyKnown
            && enemy.LastKnownPosition != null
            && enemy.Path.PathLength <= Bot.Info.PersonalitySettings.General.DOGFIGHT_PATH_DIST_START
            && (
                (enemy.Seen && enemy.TimeSinceSeen < Bot.Info.PersonalitySettings.General.DOGFIGHT_TIMESINCESEEN_START)
                || enemy.Status.ShotMeRecently
            );
    }

    private bool shallClearDogfightTarget(Enemy enemy)
    {
        if (!enemy.EnemyKnown || enemy.LastKnownPosition == null)
        {
            return true;
        }

        float pathDist = enemy.Path.PathLength;
        var settings = Bot.Info.PersonalitySettings.General;
        if (pathDist > settings.DOGFIGHT_PATH_DIST_END)
        {
            return true;
        }

        return !enemy.IsVisible && enemy.TimeSinceSeen > settings.DOGFIGHT_TIMESINCESEEN_END;
    }

    private float _changeDFTargetTime;

    private Enemy _lastDogFightTarget;

    private void checkClear(string profileID, Enemy enemy)
    {
        if (_lastDogFightTarget != null && _lastDogFightTarget.EnemyProfileId == profileID)
        {
            _lastDogFightTarget = null;
        }
    }
}
