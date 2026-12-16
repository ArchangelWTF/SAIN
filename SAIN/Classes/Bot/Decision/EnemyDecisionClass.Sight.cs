using SAIN.Preset.Shared.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.Decision;

public partial class EnemyDecisionClass
{
    private readonly LastSeenAngle<Vector3> _sight = new();

    private bool KeepLastSeenAngle(Enemy enemy, EnemyList known, out ECombatDecision result)
    {
        result = Bot.Decision.CurrentCombatDecision;
        var settings = GlobalSettings.General;
        if (!settings.KeepLastSeenAngle || !Bot.SAINLayersActive || Bot.DoorTactic.Active)
        {
            _sight.Clear();
            return false;
        }

        if (enemy.IsVisible)
        {
            if (enemy.Seen && enemy.KnownPlaces.LastSeenPlace is { } place)
            {
                _sight.Observe(enemy, Time.time, place.Position, result);
            }
            else
            {
                _sight.Clear();
            }

            return false;
        }

        bool otherThreat = false;
        foreach (var other in known)
        {
            if (other != enemy && other != null && (other.IsVisible || other.Status.ShotAtMeRecently))
            {
                otherThreat = true;
                break;
            }
        }

        return _sight.TryKeep(
            enemy,
            result,
            Time.time,
            enemy.TimeSinceSeen,
            enemy.RealDistance,
            otherThreat,
            false,
            settings.SightCloseDistance,
            settings.SightMaxDistance,
            settings.SightCloseDuration,
            settings.SightMediumDuration
        );
    }

    internal bool TryLookAtLastSeen(Enemy enemy, out Vector3 aim)
    {
        aim = default;
        if (enemy == null || enemy.IsVisible || !TacticalDecisionOwnsMovement || !_sight.TryAim(enemy, Time.time, out aim))
        {
            return false;
        }

        aim.y += 1.2f;
        return true;
    }
}
