using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.SubComponents.CoverFinder;

namespace SAIN.SAINComponent.Classes;

public partial class SAINCoverClass
{
    private CoverPoint medicalHandoff;
    private bool SurgerySelected => Bot.Decision.CurrentSelfDecision == ESelfActionType.Surgery;

    internal void RememberMedicalCover()
    {
        medicalHandoff = null;
        if (SurgerySelected && TacticalRoleScope.OwnsNativeCorrections(Bot))
            medicalHandoff = MedicalCoverAtFeet();
    }

    internal void ClearMedicalCover() => medicalHandoff = null;

    internal CoverPoint MedicalCoverAtFeet()
    {
        var current = CoverInUse;
        if (current != null || CoverPoint_MovingTo != null || !SurgerySelected)
            medicalHandoff = null;
        var point = current ?? CoverPoint_MovingTo ?? medicalHandoff;
        if (point == null || point.Collider == null || point.CoverData.IsBad || point.Spotted ||
            SeasonalCover.FoliageCoverCollider(point.Collider) ||
            point.GetStraightDistanceStatus(point.GetDistance(Bot.Position)) != CoverStatus.InCover)
        {
            medicalHandoff = null;
            return null;
        }
        return point;
    }
}
