using System.Collections.Generic;
using EFT;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.Decision;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.EnemyClasses;

public partial class SAINEnemyController
{
    private ThreatPriority threatPriority;
    private List<ThreatContact> threatContacts;
    private readonly Dictionary<string, Enemy> reviewedThreats = new();
    private Enemy chosenThreat;
    private Enemy reviewedGoal;
    private int reviewedCount;
    private float nextThreatCheck;
    private float lastIncomingHit;
    private bool nearbyEnemyAppeared;
    private int lastThreatFrame = -1;
    private static int threatFrame = -1;
    private static int threatReviews;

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
            nearbyEnemyAppeared = true;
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
            chosenThreat = null;
            reviewedCount = 0;
            threatPriority?.Reset();
            return null;
        }
        if (KnownEnemies.Count < 2)
        {
            chosenThreat = null;
            reviewedCount = 0;
            nearbyEnemyAppeared = false;
            return null;
        }
        bool valid = chosenThreat != null && KnownEnemies.Contains(chosenThreat) && UsableThreat(chosenThreat);
        float now = Time.time;
        int frame = Time.frameCount;
        if (
            lastThreatFrame == frame
            || (chosenThreat == null || valid)
                && ReferenceEquals(reviewedGoal, GoalEnemy)
                && KnownEnemies.Count == reviewedCount
                && now < nextThreatCheck
                && Bot.Medical.TimeLastShot <= lastIncomingHit
                && !nearbyEnemyAppeared
        )
        {
            return valid ? chosenThreat : null;
        }
        if (threatFrame != frame)
        {
            threatFrame = frame;
            threatReviews = 0;
        }
        if (threatReviews >= 4)
        {
            return valid ? chosenThreat : null;
        }
        threatReviews++;
        lastThreatFrame = frame;
        lastIncomingHit = Bot.Medical.TimeLastShot;
        nearbyEnemyAppeared = false;
        nextThreatCheck = now + settings.Interval;
        reviewedCount = KnownEnemies.Count;
        (threatContacts ??= new(8)).Clear();
        reviewedThreats.Clear();
        int current = -1;
        for (int i = 0; i < KnownEnemies.Count; i++)
        {
            var enemy = KnownEnemies[i];
            if (enemy?.EnemyProfileId == null || !reviewedThreats.TryAdd(enemy.EnemyProfileId, enemy))
            {
                continue;
            }
            if (ReferenceEquals(enemy, GoalEnemy))
            {
                current = threatContacts.Count;
            }
            if (!UsableThreat(enemy))
            {
                threatContacts.Add(default);
                continue;
            }
            var heard = enemy.KnownPlaces.LastHeardPlace;
            threatContacts.Add(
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
        int selected = (threatPriority ??= new()).Choose(threatContacts, current, now, settings);
        chosenThreat = selected >= 0 ? reviewedThreats[threatContacts[selected].Id] : null;
        reviewedGoal = chosenThreat ?? GoalEnemy;
        reviewedThreats.Clear();
        return chosenThreat;
    }
}
