using UnityEngine;

namespace SAIN.SAINComponent.SubComponents.CoverFinder;

public struct SainBotColliderData(Collider collider)
{
    private const float RETRY_DELAY = 2f;
    private const float RETRY_MOVE_DISTANCE_SQR = 2f * 2f;

    public Collider Collider = collider;
    public CoverPoint CoverPoint = null;
    public float SqrMagnitude;
    private readonly Collider _originalCollider = collider;
    private readonly Transform _originalTransform = collider != null ? collider.transform : null;
    private float _retryTime;
    private Vector3 _failedBotPosition;
    private Vector3 _failedTargetPosition;

    // Components keep their Transform even when a door moves or gets reparented.
    // The public Collider field can still be replaced by an external caller.
    internal readonly Vector3 CurrentPosition
    {
        get { return ReferenceEquals(Collider, _originalCollider) ? _originalTransform.position : Collider.transform.position; }
    }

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
