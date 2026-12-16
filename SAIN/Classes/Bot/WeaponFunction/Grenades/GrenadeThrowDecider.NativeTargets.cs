using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.WeaponFunction;

public partial class GrenadeThrowDecider
{
    private bool FindThrowTarget(Enemy enemy)
    {
        Bot.Memory.Location.ObserveTacticalEnvironment(ceiling: true);
        EnemyPlace lastKnown = enemy.KnownPlaces.LastKnownPlace;
        bool judge = GlobalSettings.General.JudgeOffensiveGrenades && TacticalRoleScope.Supports(Bot) && TacticalIntegration.Allows(Bot);
        if (judge && lastKnown != null)
        {
            float range = GlobalSettings.General.TacticalThrowRange;
            float distanceSquared = (Bot.Position - lastKnown.Position).sqrMagnitude;
            float age = enemy.TimeSinceLastKnownUpdated;
            if (!float.IsFinite(distanceSquared) || distanceSquared > range * range || !float.IsFinite(age) || age < 0f || age > 20f)
            {
                return false;
            }
        }

        if (lastKnown != null)
        {
            Vector3 lastKnownPos = lastKnown.Position;
            if (!CheckFriendlyDistances(lastKnownPos))
            {
                return false;
            }

            var angles = Bot.Memory.Location.IsIndoors ? _indoorAngles : _outdoorAngles;
            if (TryThrowToPos(lastKnownPos, "LastKnownPosition", lastKnown.DistanceToBot, angles))
            {
                return true;
            }

            if (CheckCanThrowBlindCorner(enemy, lastKnownPos))
            {
                return true;
            }
        }

        return false;
    }

    private bool CheckCanThrowBlindCorner(Enemy enemy, Vector3 lastKnownPos)
    {
        Vector3? blindCorner = enemy.VisiblePathPoint;
        if (blindCorner == null)
        {
            return false;
        }

        Vector3 blindCornerPos = blindCorner.Value;
        float sqrMag = (blindCornerPos - lastKnownPos).sqrMagnitude;
        if (sqrMag > _blindCornerDistToLastKnown_Max_SQR)
        {
            return false;
        }

        if (!CheckFriendlyDistances(blindCornerPos))
        {
            return false;
        }

        if (TryThrowToPos(blindCornerPos, "BlindCornerToEnemy", Mathf.Sqrt(sqrMag), AIGreandeAng.ang5))
        {
            return true;
        }

        return false;
    }
}
