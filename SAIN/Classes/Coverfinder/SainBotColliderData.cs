using UnityEngine;

namespace SAIN.SAINComponent.SubComponents.CoverFinder;

public struct SainBotColliderData(Collider collider)
{
    private const float RETRY_DELAY = 2f;
    private const float RETRY_MOVE_DISTANCE_SQR = 2f * 2f;

    public Collider Collider = collider;

    // Cover colliders do not move, so the bounds are read once
    internal readonly Bounds Bounds = collider != null ? collider.bounds : default;
    public CoverPoint CoverPoint = null;
    public float SqrMagnitude;
    private float _retryTime;
    private Vector3 _failedBotPosition;
    private Vector3 _failedTargetPosition;

    public void SetRetry(float time, Vector3 botPosition, Vector3 targetPosition)
    {
        _retryTime = time + RETRY_DELAY;
        _failedBotPosition = botPosition;
        _failedTargetPosition = targetPosition;
    }

    // A rejected collider usually fails again until the bot or the target moves
    public readonly bool ShallSkipRetry(float time, Vector3 botPosition, Vector3 targetPosition)
    {
        return time < _retryTime
            && (botPosition - _failedBotPosition).sqrMagnitude < RETRY_MOVE_DISTANCE_SQR
            && (targetPosition - _failedTargetPosition).sqrMagnitude < RETRY_MOVE_DISTANCE_SQR;
    }

    public static bool operator ==(SainBotColliderData left, SainBotColliderData right)
    {
        return Equals(left.Collider, right.Collider);
    }

    public static bool operator !=(SainBotColliderData left, SainBotColliderData right)
    {
        return !(left == right);
    }

    public static bool operator ==(SainBotColliderData left, Collider right)
    {
        return Equals(left.Collider, right);
    }

    public static bool operator !=(SainBotColliderData left, Collider right)
    {
        return !(left == right);
    }

    public static bool operator ==(Collider left, SainBotColliderData right)
    {
        return Equals(left, right.Collider);
    }

    public static bool operator !=(Collider left, SainBotColliderData right)
    {
        return !(left == right);
    }

    public override bool Equals(object obj)
    {
        if (obj is SainBotColliderData other)
        {
            return this == other;
        }

        if (obj is Collider collider)
        {
            return this == collider;
        }

        return false;
    }

    public override int GetHashCode()
    {
        return Collider != null ? Collider.GetHashCode() : 0;
    }
}
