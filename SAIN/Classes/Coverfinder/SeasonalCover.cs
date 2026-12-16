using System.Runtime.CompilerServices;
using SAIN.Components;
using SAIN.SAINComponent.Classes;
using UnityEngine;

namespace SAIN.SAINComponent.SubComponents.CoverFinder;

internal static class SeasonalCover
{
    private sealed class SeasonalPositionCheck
    {
        internal ESeason Season;
        internal Vector3 Position;
        internal bool Checked;
        internal bool Inside;
        internal int ProtectionFrame = -1;
        internal Vector3 Threat;
        internal bool Protected;
    }

    private static readonly ConditionalWeakTable<CoverPoint, SeasonalPositionCheck> _seasonalCoverPositions = new();

    internal static bool FilterEnabled
    {
        get
        {
            return SeasonsController.Controller?.Season is ESeason.Autumn or ESeason.AutumnLate or ESeason.Winter
                && SAINPlugin.LoadedPreset.GlobalSettings.General.FilterSeasonalFoliage;
        }
    }

    internal static bool Active(BotComponent bot)
    {
        return FilterEnabled && bot.GoalEnemy != null && TacticalRoleScope.Supports(bot) && TacticalIntegration.Allows(bot);
    }

    internal static bool FoliageCoverCollider(Collider? collider)
    {
        return collider != null && ((1 << collider.gameObject.layer) & (int)LayersMaskController.Foliage) != 0;
    }

    // Static foliage occupancy can be cached independently of the threat.
    private static bool CoverPositionInFoliage(Vector3 position)
    {
        return Physics.CheckSphere(position + Vector3.up, .05f, LayersMaskController.Foliage, QueryTriggerInteraction.Collide);
    }

    private static bool SolidCoverBetween(Vector3 position, Vector3 threat)
    {
        return NearbySolidBetween(position + Vector3.up, threat + Vector3.up);
    }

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

    internal static bool BareFoliageAt(Vector3 position, Vector3 threat)
    {
        return CoverPositionInFoliage(position) && !SolidCoverBetween(position, threat);
    }

    internal static bool SeasonalCoverUsable(BotComponent b, CoverPoint? point)
    {
        if (point == null || !Active(b))
        {
            return true;
        }

        if (FoliageCoverCollider(point.Collider))
        {
            return false;
        }

        // Retained/custom points may predate the seasonal change or bypass the
        // native analyzer. Cache static occupancy by point/position/season.
        var check = _seasonalCoverPositions.GetOrCreateValue(point);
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
        {
            return true;
        }

        if (b.GoalEnemy?.LastKnownPosition is not Vector3 threat)
        {
            return false;
        }

        if (check.ProtectionFrame != Time.frameCount || check.Threat != threat)
        {
            check.Protected = SolidCoverBetween(point.Position, threat);
            check.Threat = threat;
            check.ProtectionFrame = Time.frameCount;
        }

        return check.Protected;
    }
}
