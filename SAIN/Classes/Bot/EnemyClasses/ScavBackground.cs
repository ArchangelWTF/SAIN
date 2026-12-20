using EFT;
using SAIN.Components;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.EnemyClasses;

// Never classify an entire row of the direction matrix as idle. It includes unknown human players.
internal static class ScavBackground
{
    internal static bool Eligible(BotComponent bot)
    {
        var profile = bot.Info.Profile;
        return profile.WildSpawnType == WildSpawnType.assault
            && !profile.IsPlayerScav
            && !bot.SAINLayersActive
            && bot.GoalEnemy == null
            && bot.EnemyController.KnownEnemies.Count == 0
            && !bot.BotOwner.Memory.IsUnderFire;
    }

    // A ray write invalidates the cached miss even before LineOfSight becomes true.
    internal static bool Dormant(Enemy enemy, float now)
    {
        return enemy.IsAI
            && enemy.Vision.EnemyParts.HasCachedMiss(now)
            && !enemy.EnemyKnown
            && !enemy.IsCurrentEnemy
            && !enemy.IsVisible
            && !enemy.EnemyInfo.IsVisible
            && !enemy.Heard
            && !enemy.Seen
            && !enemy.IsSniper
            && enemy.KnownPlaces.LastKnownPlace == null;
    }

    // Only trim redundant rear sweeps on distant, occluded AI. Recheck the live bearing
    // on every normally due sweep so a turn never has to wait for the background timer.
    internal static bool Behind(Vector3 offset, Vector3 forward, float fieldOfView)
    {
        float distanceSq = offset.sqrMagnitude;
        if (distanceSq < 20f * 20f || fieldOfView > 180f)
        {
            return false;
        }

        float dot = Vector3.Dot(offset, forward);
        return dot < 0f && dot * dot > 0.25f * distanceSq * forward.sqrMagnitude;
    }
}
