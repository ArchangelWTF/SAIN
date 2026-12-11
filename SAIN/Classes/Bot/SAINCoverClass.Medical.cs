using SAIN.Preset.Shared.Enums;
using UnityEngine;
using SAIN.SAINComponent.SubComponents.CoverFinder;

namespace SAIN.SAINComponent.Classes;

public partial class SAINCoverClass
{
    private CoverPoint medicalHandoff;
    private bool SurgerySelected => Bot.Decision.CurrentSelfDecision == ESelfActionType.Surgery;

    // A selected cover point is a movement order. Check the bot's current position and pose before opening a kit.
    internal bool CanStartTreatmentHere(Vector3? lastContact = null)
    {
        if (!TacticalRoleScope.OwnsNativeCorrections(Bot)) return true;
        if (Bot.BotOwner.Memory.IsUnderFire || Bot.Medical.TimeSinceShot < 0.5f) return false;

        var atFeet = MedicalCoverAtFeet();
        if (CoverPoint_MovingTo != null && atFeet == null) return false;
        var goal = Bot.GoalEnemy;
        Vector3? primary = goal?.LastKnownPosition ?? lastContact;
        if (goal?.IsVisible == true || (primary.HasValue && !ShelteredFrom(primary.Value))) return false;

        bool checkedThreat = primary.HasValue;
        foreach (var other in Bot.EnemyController.KnownEnemies)
        {
            if (other == goal) continue;
            if (other.IsVisible) return false;
            if (other.TimeSinceLastKnownUpdated >= 30f || other.LastKnownPosition is not Vector3 known) continue;
            if (!ShelteredFrom(known)) return false;
            checkedThreat = true;
        }
        // During the handoff the last contact can differ from a newly selected enemy.
        if (lastContact.HasValue && goal?.LastKnownPosition is Vector3 current && current != lastContact.Value)
            return ShelteredFrom(lastContact.Value);
        return checkedThreat || atFeet != null || goal == null;
    }

    private bool ShelteredFrom(Vector3 contact)
    {
        var eye = Bot.Transform.EyePosition;
        var chest = Vector3.Lerp(Bot.Position, eye, 0.7f);
        var threat = contact + Vector3.up * 1.5f;
        return SeasonalCover.NearbySolidBetween(chest, threat) && SeasonalCover.NearbySolidBetween(eye, threat);
    }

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
