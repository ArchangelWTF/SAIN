using System;
using System.Runtime.CompilerServices;
using SAIN.Components;
using SAIN.SAINComponent.Classes;
using UnityEngine;

namespace SAIN.SAINComponent.SubComponents.CoverFinder;

internal static class SeasonalCover
{
    private static readonly Collider[] seasonalCoverOverlaps = new Collider[8];

    private sealed class SeasonalPositionCheck
    {
        internal ESeason Season;
        internal Vector3 Position;
        internal bool Checked,
            Inside;
        internal int ProtectionFrame = -1;
        internal Vector3 Threat;
        internal bool Protected;
    }

    private static readonly ConditionalWeakTable<
        CoverPoint,
        SeasonalPositionCheck
    > seasonalCoverPositions = new();

    internal static bool Active(BotComponent bot) =>
        SeasonsController.Controller?.Season is ESeason.Autumn or ESeason.AutumnLate or ESeason.Winter &&
        bot.GoalEnemy != null && SAINPlugin.LoadedPreset.GlobalSettings.General.FilterSeasonalFoliage &&
        TacticalRoleScope.Supports(bot) && TacticalIntegration.Allows(bot);

    internal static bool FoliageCoverCollider(Collider? collider) =>
        collider != null
        && ((1 << collider.gameObject.layer) & (int)LayersMaskController.Foliage) != 0;

    // Static foliage occupancy can be cached independently of the threat.
    private static bool CoverPositionInFoliage(Vector3 position)
    {
        try
        {
            return Physics.OverlapSphereNonAlloc(
                    position + Vector3.up,
                    .05f,
                    seasonalCoverOverlaps,
                    LayersMaskController.Foliage,
                    QueryTriggerInteraction.Collide
                ) > 0;
        }
        finally
        {
            Array.Clear(seasonalCoverOverlaps, 0, seasonalCoverOverlaps.Length);
        }
    }

    private static bool SolidCoverBetween(Vector3 position, Vector3 threat) =>
        NearbySolidBetween(position + Vector3.up, threat + Vector3.up);

    internal static bool NearbySolidBetween(Vector3 origin, Vector3 target)
    {
        var towardThreat = target - origin;
        float distance = towardThreat.magnitude;
        return distance > 0f
            && Physics.Raycast(
                origin,
                towardThreat / distance,
                Mathf.Min(distance, 3f),
                LayersMaskController.HighPolyWithTerrainMask & ~(int)LayersMaskController.Foliage,
                QueryTriggerInteraction.Ignore
            );
    }

    internal static bool BareFoliageAt(Vector3 position, Vector3 threat) =>
        CoverPositionInFoliage(position) && !SolidCoverBetween(position, threat);

    internal static bool SeasonalCoverUsable(BotComponent b, CoverPoint? point)
    {
        if (point == null || !Active(b))
            return true;
        if (FoliageCoverCollider(point.Collider))
            return false;
        // Retained/custom points may predate the seasonal change or bypass the
        // native analyzer. Cache static occupancy by point/position/season.
        var check = seasonalCoverPositions.GetOrCreateValue(point);
        var season = SeasonsController.Controller!.Season;
        if (!check.Checked || check.Season != season || check.Position != point.Position)
        {
            check.Inside = CoverPositionInFoliage(point.Position);
            check.Season = season;
            check.Position = point.Position;
            check.Checked = true;
            check.ProtectionFrame = -1;
        }
        if (!check.Inside)
            return true;
        if (b.GoalEnemy?.LastKnownPosition is not Vector3 threat)
            return false;
        if (check.ProtectionFrame != Time.frameCount || check.Threat != threat)
        {
            check.Protected = SolidCoverBetween(point.Position, threat);
            check.Threat = threat;
            check.ProtectionFrame = Time.frameCount;
        }
        return check.Protected;
    }

}
