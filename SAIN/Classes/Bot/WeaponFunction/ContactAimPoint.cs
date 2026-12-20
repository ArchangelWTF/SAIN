using SAIN.Classes;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.WeaponFunction;

internal static class ContactAimPoint
{
    internal static Vector3 Calculate(Vector3 muzzle, Vector3 target, Vector3 velocity, float speed, bool preparedMarksmanShot)
    {
        if (!preparedMarksmanShot)
        {
            return target + PlayerMovementController.Util.CalculateBallisticOffset(muzzle, target, velocity, speed);
        }

        // EFT 4.1's TrajectoryCalculator.NextForBot applies drag without gravity to AI gunfire.
        // On a prepared PMC shot at an unaware Sniper Scav, lead a moving target without lifting the aim over the post.
        if (velocity.sqrMagnitude == 0f || !float.IsFinite(speed) || speed <= 0f)
        {
            return target;
        }

        return target + velocity * ((target - muzzle).magnitude / speed);
    }
}
