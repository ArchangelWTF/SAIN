namespace SAIN.SAINComponent.Classes;

internal static class CoverTravelObservation
{
    // Use the physical gaze and horizontal velocity. A path's requested heading
    // can still point at an enemy after the bot has turned away.
    internal static bool Facing(float horizontalSpeedSquared, float gazeX, float gazeZ, float contactX, float contactZ)
    {
        if (!float.IsFinite(horizontalSpeedSquared) || horizontalSpeedSquared < .04f) return false;
        float dot = gazeX * contactX + gazeZ * contactZ;
        float lengths = (gazeX * gazeX + gazeZ * gazeZ) * (contactX * contactX + contactZ * contactZ);
        // Positive dot rejects the opposite cone. cos(45 degrees) squared is 0.5.
        return dot > 0f && lengths > 1e-10f && float.IsFinite(lengths) && dot * dot >= .5f * lengths;
    }
}
