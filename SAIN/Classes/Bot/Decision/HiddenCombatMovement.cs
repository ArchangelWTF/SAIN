using System.Numerics;
using SAIN.Preset.Shared.Enums;

namespace SAIN.SAINComponent.Classes.Decision;

// R_F's movement watch follows a real Search, Rush or tactical FallBack across decision changes.
internal sealed class HiddenCombatMovement
{
    private float since = -1;
    private Vector3 origin;
    internal float MoveBanUntil { get; private set; }
    internal float FallBackBanUntil { get; private set; }

    internal void Reset()
    {
        since = -1f;
        MoveBanUntil = FallBackBanUntil = 0f;
    }

    internal bool Observe(float now, Vector3 position, ECombatDecision action, bool utilityFallBack, bool inCover, float distanceToContact)
    {
        bool fallingBack = action == ECombatDecision.SeekCover && utilityFallBack && !inCover;
        if (!fallingBack && action != ECombatDecision.Search && action != ECombatDecision.RushEnemy)
        {
            since = -1f;
            return false;
        }
        if (since < 0f || now < since || Vector3.DistanceSquared(origin, position) > .25f)
        {
            since = now;
            origin = position;
            return false;
        }
        float limit =
            fallingBack ? 5f
            : action == ECombatDecision.Search && distanceToContact < 2f ? 2f
            : 6f;
        if (now - since < limit)
        {
            return false;
        }
        since = -1f;
        FallBackBanUntil = now + 15f;
        if (fallingBack)
        {
            return false;
        }
        MoveBanUntil = now + 12f;
        return true;
    }
}
