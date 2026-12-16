namespace SAIN.SAINComponent.Classes;

internal static class MarksmanRules
{
    // Scale only the error around the prepared aim point. Do not edit the
    // persistent bot preset or the underlying accuracy sample.
    internal const float OpeningErrorScale = .10f;

    internal static float OpeningError(float normal, bool prepared)
    {
        return prepared ? normal * OpeningErrorScale : normal;
    }

    internal static bool PreferHead(float roll, bool exposed)
    {
        return exposed && roll < .85f;
    }

    internal static bool Unseen(bool personallySeen, bool visible, bool targeted, bool pressure)
    {
        return !personallySeen && !visible && !targeted && !pressure;
    }

    // Use the same distant-contact boundary as W05. Do not penalize other encounters.
    internal static bool OutOfRange(bool marksman, bool pmc, string held, float range)
    {
        return marksman && pmc && held == "shotgun" && range >= 80f;
    }

    internal static bool BetterSlot(string other, bool usable, int rounds)
    {
        return usable && rounds > 0 && other is "assaultRifle" or "assaultCarbine" or "marksmanRifle" or "sniperRifle" or "machinegun";
    }

    internal static bool Defer(ref float since, float now, bool unsuitable, bool danger, bool busy)
    {
        if (!unsuitable || danger || busy || since > now)
        {
            since = -1f;
        }

        if (!unsuitable || danger || busy)
        {
            return false;
        }

        if (since < 0f)
        {
            since = now;
        }

        return now - since >= 5f;
    }

    internal const float PostRadius = 20f;
    internal const float ApproachRadius = PostRadius + 16f;
    internal const float PostHeight = 4f;

    internal static bool BelowPost(float rise, float horizontalSquared)
    {
        return rise >= PostHeight && horizontalSquared < PostRadius * PostRadius;
    }

    // Test the whole NavMesh segment, including a shortcut between valid corners.
    internal static bool ClearsBase(float ax, float az, float bx, float bz, float clearance)
    {
        float x = bx - ax;
        float z = bz - az;
        float length = x * x + z * z;
        float t = length > .0001f ? System.Math.Clamp(-(ax * x + az * z) / length, 0f, 1f) : 0f;
        float px = ax + x * t;
        float pz = az + z * t;
        return px * px + pz * pz >= clearance * clearance;
    }
}
