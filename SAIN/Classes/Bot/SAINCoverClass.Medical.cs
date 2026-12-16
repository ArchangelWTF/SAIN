using SAIN.Models.Enums;
using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.SubComponents.CoverFinder;
using UnityEngine;
using UnityEngine.AI;

namespace SAIN.SAINComponent.Classes;

public partial class SAINCoverClass
{
    private CoverPoint _medicalHandoff;

    private bool SurgerySelected
    {
        get { return Bot.Decision.CurrentSelfDecision == ESelfActionType.Surgery; }
    }

    // A pending self action normally requests a sprint. Keep an existing walk available for first aid.
    private bool KeepWalkingForFirstAid()
    {
        return (Bot.Decision.CurrentSelfDecision == ESelfActionType.FirstAid || Bot.BotOwner.Medecine?.FirstAid?.Using == true)
            && TacticalRoleScope.OwnsNativeCorrections(Bot)
            && !Bot.Player.IsSprintEnabled
            && !Bot.BotOwner.Memory.IsUnderFire
            && Bot.Medical.TimeSinceShot >= .5f;
    }

    internal bool WalkingToMedicalCover()
    {
        var path = Bot.Mover.ActivePath;
        // The broader Moving flag also includes paused routes and door interactions.
        if (
            path == null
            || path.Status != EBotMoveStatus.Moving
            || path.Crawling
            || path.PathStatus != NavMeshPathStatus.PathComplete
            || Bot.Player.IsSprintEnabled
            || Bot.BotOwner.DoorOpener.Interacting
        )
        {
            return false;
        }

        var cover = Bot.AfterContact.TreatmentCover(path.NavMeshPath) ?? CoverPoint_MovingTo;
        if (
            cover?.Collider == null
            || cover.CoverData.IsBad
            || cover.Spotted
            || (path.Destination - cover.Position).sqrMagnitude > 1f
            || SeasonalCover.FoliageCoverCollider(cover.Collider)
            || cover.GetStraightDistanceStatus(cover.GetDistance(Bot.Position)) == CoverStatus.InCover
        )
        {
            return false;
        }

        // A queued path, a stationary turn and vertical motion alone do not count as a walk.
        var velocity = Bot.Player.Velocity;
        return velocity.x * velocity.x + velocity.z * velocity.z >= .04f;
    }

    internal bool CanStartTreatmentHere(Vector3? lastContact = null, bool firstAid = false)
    {
        if (!TacticalRoleScope.OwnsNativeCorrections(Bot))
        {
            return true;
        }

        if (Bot.BotOwner.Memory.IsUnderFire || Bot.Medical.TimeSinceShot < 0.5f)
        {
            return false;
        }

        if (firstAid && WalkingToMedicalCover())
        {
            return true;
        }

        var atFeet = MedicalCoverAtFeet();
        if (CoverPoint_MovingTo != null && atFeet == null)
        {
            return false;
        }

        var goal = Bot.GoalEnemy;
        Vector3? primary = goal?.LastKnownPosition ?? lastContact;
        if (goal?.IsVisible == true || (primary.HasValue && !ShelteredFrom(primary.Value)))
        {
            return false;
        }

        bool checkedThreat = primary.HasValue;
        foreach (var other in Bot.EnemyController.KnownEnemies)
        {
            if (other == goal)
            {
                continue;
            }

            if (other.IsVisible)
            {
                return false;
            }

            if (other.TimeSinceLastKnownUpdated >= 30f || other.LastKnownPosition is not Vector3 known)
            {
                continue;
            }

            if (!ShelteredFrom(known))
            {
                return false;
            }

            checkedThreat = true;
        }

        // During the handoff the last contact can differ from a newly selected enemy.
        if (lastContact.HasValue && goal?.LastKnownPosition is Vector3 current && current != lastContact.Value)
        {
            return ShelteredFrom(lastContact.Value);
        }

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
        _medicalHandoff = null;
        if (SurgerySelected && TacticalRoleScope.OwnsNativeCorrections(Bot))
        {
            _medicalHandoff = MedicalCoverAtFeet();
        }
    }

    internal void ClearMedicalCover()
    {
        _medicalHandoff = null;
    }

    internal CoverPoint MedicalCoverAtFeet()
    {
        var current = CoverInUse;
        if (current != null || CoverPoint_MovingTo != null || !SurgerySelected)
        {
            _medicalHandoff = null;
        }

        var point = current ?? CoverPoint_MovingTo ?? _medicalHandoff;
        if (
            point == null
            || point.Collider == null
            || point.CoverData.IsBad
            || point.Spotted
            || SeasonalCover.FoliageCoverCollider(point.Collider)
            || point.GetStraightDistanceStatus(point.GetDistance(Bot.Position)) != CoverStatus.InCover
        )
        {
            _medicalHandoff = null;
            return null;
        }

        return point;
    }
}
