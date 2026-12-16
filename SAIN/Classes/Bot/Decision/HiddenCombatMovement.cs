using System.Numerics;
using SAIN.Preset.Shared.Enums;

namespace SAIN.SAINComponent.Classes.Decision;

// R_F's movement watch follows a real Search, Rush or tactical FallBack across decision changes.
internal sealed class HiddenCombatMovement
{
    private float _since = -1;
    private Vector3 _origin;

    internal float MoveBanUntil { get; private set; }
    internal float FallBackBanUntil { get; private set; }

    internal void Reset()
    {
        _since = -1f;
        MoveBanUntil = FallBackBanUntil = 0f;
    }

    internal bool Observe(float now, Vector3 position, ECombatDecision action, bool utilityFallBack, bool inCover, float distanceToContact)
    {
        bool fallingBack = action == ECombatDecision.SeekCover && utilityFallBack && !inCover;
        if (!fallingBack && action != ECombatDecision.Search && action != ECombatDecision.RushEnemy)
        {
            _since = -1f;
            return false;
        }

        if (_since < 0f || now < _since || Vector3.DistanceSquared(_origin, position) > .25f)
        {
            _since = now;
            _origin = position;
            return false;
        }

        float limit =
            fallingBack ? 5f
            : action == ECombatDecision.Search && distanceToContact < 2f ? 2f
            : 6f;
        if (now - _since < limit)
        {
            return false;
        }

        _since = -1f;
        FallBackBanUntil = now + 15f;
        if (fallingBack)
        {
            return false;
        }

        MoveBanUntil = now + 12f;
        return true;
    }
}
