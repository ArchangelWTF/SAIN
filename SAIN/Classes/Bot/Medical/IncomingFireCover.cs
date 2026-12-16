using System;

namespace SAIN.SAINComponent.Classes;

// COMET A15. A direct hit supplies a short-lived personal cue, never an aim point.
internal struct IncomingFireCover
{
    private string _shooter;
    private float _expires;

    internal bool Pending
    {
        get { return _shooter != null; }
    }

    internal bool Selected { get; set; }
    internal bool Accepted { get; set; }

    internal static bool Qualifies(float squaredDistance, float minimum, bool bullet, bool delayed)
    {
        return bullet
            && !delayed
            && !float.IsInfinity(squaredDistance)
            && minimum >= 10f
            && minimum <= 500f
            && squaredDistance >= minimum * minimum;
    }

    internal static int? Sector(float x, float y, float z)
    {
        double horizontalSquared = (double)x * x + (double)z * z;
        double lengthSquared = horizontalSquared + (double)y * y;
        if (
            double.IsNaN(lengthSquared)
            || double.IsInfinity(lengthSquared)
            || lengthSquared < 0.0001 * 0.0001
            || horizontalSquared < 0.0625 * lengthSquared
        )
        {
            return null;
        }

        double angle = Math.Atan2(-x, -z) * 180d / Math.PI;
        return ((int)Math.Floor((angle + 45d) / 90d) * 90 + 360) % 360;
    }

    internal void Remember(string shooter, float now)
    {
        if (_shooter != shooter || now >= _expires)
        {
            Selected = false;
            Accepted = false;
        }

        _shooter = shooter;
        _expires = now + 3f;
    }

    internal void Expire(float now)
    {
        if (now >= _expires)
        {
            this = default;
        }
    }

    internal void Forget(string shooter)
    {
        if (_shooter == shooter)
        {
            this = default;
        }
    }

    internal bool WantsCover(string shooter, float now, bool personallySpotted, bool inCover)
    {
        if (now >= _expires || (_shooter == shooter && (personallySpotted || inCover)))
        {
            this = default;
        }

        return Pending && _shooter == shooter;
    }
}
