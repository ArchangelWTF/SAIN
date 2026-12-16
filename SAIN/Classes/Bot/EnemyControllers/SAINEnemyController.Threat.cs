using System.Collections.Generic;
using EFT;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.Decision;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.EnemyClasses;

public partial class SAINEnemyController
{
    private ThreatPriority _threatPriority;
    private List<ThreatContact> _threatContacts;
    private readonly Dictionary<string, Enemy> _reviewedThreats = new();
    private Enemy _chosenThreat;
    private Enemy _reviewedGoal;
    private int _reviewedCount;
    private float _nextThreatCheck;
    private float _lastIncomingHit;
    private bool _nearbyEnemyAppeared;
    private int _lastThreatFrame = -1;
    private static int _threatFrame = -1;
    private static int _threatReviews;

    private void OnThreatVisibility(bool visible, Enemy enemy)
    {
        if (!visible || enemy == null || ReferenceEquals(enemy, GoalEnemy))
        {
            return;
        }

        var seen = enemy.KnownPlaces.LastSeenPlace;
        float distance = SAINPlugin.LoadedPreset.GlobalSettings.General.ThreatPriority.CloseDistance;
        if (seen == null || (seen.Position - Bot.Position).sqrMagnitude <= distance * distance)
        {
            _nearbyEnemyAppeared = true;
        }
    }

    private bool UsableThreat(Enemy enemy)
    {
        if (
            enemy == null
            || !TacticalRoleScope.AllowsOpponent(Bot, enemy.EnemyPlayer)
            || !enemy.EnemyKnown
            || !enemy.CheckValid()
            || !Enemy.IsEnemyActive(enemy)
            || enemy.LastKnownPosition == null
            || enemy.EnemyPlayer == null
            || enemy.IsZombie
            || enemy.EnemyProfileId == Bot.ProfileId
            || Bot.Squad?.Members?.ContainsKey(enemy.EnemyProfileId) == true
            || !Enemies.TryGetValue(enemy.EnemyProfileId, out var registered)
            || !ReferenceEquals(registered, enemy)
        )
        {
            return false;
        }

        var group = BotOwner.BotsGroup;
        var other = enemy.EnemyPlayer.AIData?.BotOwner;
        return (group == null || other == null || !ReferenceEquals(group, other.BotsGroup) && !group.Contains(other))
            && TacticalIntegration.IsAwakeTarget(enemy.EnemyProfileId);
    }

    private Enemy PrioritizeThreat()
    {
        var settings = SAINPlugin.LoadedPreset.GlobalSettings.General.ThreatPriority;
        if (!settings.Enabled || !TacticalRoleScope.Supports(Bot) || !TacticalIntegration.Allows(Bot))
        {
            _chosenThreat = null;
            _reviewedCount = 0;
            _threatPriority?.Reset();
            return null;
        }

        if (KnownEnemies.Count < 2)
        {
            _chosenThreat = null;
            _reviewedCount = 0;
            _nearbyEnemyAppeared = false;
            return null;
        }

        bool valid = _chosenThreat != null && KnownEnemies.Contains(_chosenThreat) && UsableThreat(_chosenThreat);
        float now = Time.time;
        int frame = Time.frameCount;
        if (
            _lastThreatFrame == frame
            || (_chosenThreat == null || valid)
                && ReferenceEquals(_reviewedGoal, GoalEnemy)
                && KnownEnemies.Count == _reviewedCount
                && now < _nextThreatCheck
                && Bot.Medical.TimeLastShot <= _lastIncomingHit
                && !_nearbyEnemyAppeared
        )
        {
            return valid ? _chosenThreat : null;
        }

        if (_threatFrame != frame)
        {
            _threatFrame = frame;
            _threatReviews = 0;
        }

        if (_threatReviews >= 4)
        {
            return valid ? _chosenThreat : null;
        }

        _threatReviews++;
        _lastThreatFrame = frame;
        _lastIncomingHit = Bot.Medical.TimeLastShot;
        _nearbyEnemyAppeared = false;
        _nextThreatCheck = now + settings.Interval;
        _reviewedCount = KnownEnemies.Count;
        (_threatContacts ??= new(8)).Clear();
        _reviewedThreats.Clear();
        int current = -1;
        for (int i = 0; i < KnownEnemies.Count; i++)
        {
            var enemy = KnownEnemies[i];
            if (enemy?.EnemyProfileId == null || !_reviewedThreats.TryAdd(enemy.EnemyProfileId, enemy))
            {
                continue;
            }

            if (ReferenceEquals(enemy, GoalEnemy))
            {
                current = _threatContacts.Count;
            }

            if (!UsableThreat(enemy))
            {
                _threatContacts.Add(default);
                continue;
            }

            var heard = enemy.KnownPlaces.LastHeardPlace;
            _threatContacts.Add(
                new ThreatContact
                {
                    Id = enemy.EnemyProfileId,
                    Visible = enemy.IsVisible,
                    Facing = enemy.EnemyLookingAtMe,
                    Pmc = enemy.EnemyPlayer.Side != EPlayerSide.Savage,
                    Hurt = enemy.EnemyPlayer.HealthStatus is ETagStatus.BadlyInjured or ETagStatus.Dying,
                    Distance = enemy.RealDistance,
                    HitAt = enemy.Status.TimeLastShotMe,
                    ShotAt = enemy.Status.TimeLastShotAtMe,
                    Footsteps = heard?.SoundType is SAINSoundType.FootStep or SAINSoundType.Sprint,
                    HeardAge = heard?.TimeSincePositionUpdated ?? float.PositiveInfinity,
                    HeardDistance = heard == null ? float.PositiveInfinity : Vector3.Distance(Bot.Position, heard.Position),
                }
            );
        }

        int selected = (_threatPriority ??= new()).Choose(_threatContacts, current, now, settings);
        _chosenThreat = selected >= 0 ? _reviewedThreats[_threatContacts[selected].Id] : null;
        _reviewedGoal = _chosenThreat ?? GoalEnemy;
        _reviewedThreats.Clear();
        return _chosenThreat;
    }
}
