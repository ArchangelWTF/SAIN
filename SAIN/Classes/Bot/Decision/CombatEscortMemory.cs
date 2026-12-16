using System;
using Comfort.Common;
using EFT;
using SAIN.Components;
using SAIN.SAINComponent.Classes.EnemyClasses;

namespace SAIN.SAINComponent.Classes.Decision;

internal sealed class CombatEscortMemory
{
    private EscortSighting _sighting;

    internal void Clear()
    {
        _sighting = default;
    }

    internal double Caution(
        BotComponent bot,
        Enemy enemy,
        UnityEngine.Vector3 mark,
        float now,
        int groupContacts,
        int allies,
        double aggression
    )
    {
        if (!bot.Info.Profile.IsPMC)
        {
            return 0;
        }

        var seen = enemy.KnownPlaces.LastSeenPlace;
        var shared = enemy.KnownPlaces.LastSquadSeenPlace;
        if (shared != null && (seen == null || shared.TimeSincePositionUpdated < seen.TimeSincePositionUpdated))
        {
            seen = shared;
        }

        EnemyIdentity identity = default;
        if ((enemy.IsVisible || enemy.Seen || seen != null) && enemy.IsAI && enemy.EnemyPlayer is Player player)
        {
            identity = CombatEscortIdentities.IdentityOf(player);
            if (identity.ExpectsGroup && (enemy.IsVisible || seen != null))
            {
                float at = enemy.IsVisible ? now : now - seen.TimeSincePositionUpdated;
                var location = enemy.IsVisible ? enemy.EnemyPosition : seen.Position;
                _sighting.Observe(identity, new(location.x, location.y, location.z), at);
            }
        }

        var cue = _sighting.Near(new(mark.x, mark.y, mark.z), now);
        if (!(identity.ExpectsGroup || cue.ExpectsGroup))
        {
            return 0;
        }

        var timer = Singleton<AbstractGame>.Instance?.GameTimer;
        double? elapsed = timer?.SessionTime is TimeSpan t && t.TotalSeconds > 0 ? timer.PastTime.TotalSeconds / t.TotalSeconds : null;
        return new EnemyRoleAssessment(identity, cue, elapsed, groupContacts, allies).Caution(aggression);
    }
}
