using UnityEngine;

namespace SAIN.SAINComponent.Classes.EnemyClasses;

public class RaycastResult
{
    public float TimeLastChecked { get; private set; }
    public float TimeLastSuccess { get; private set; }
    public RaycastHit LastRaycastHit { get; private set; }
    public BodyPartCollider LastSuccessBodyPart { get; private set; }

    private Vector3 _lastSuccessLocalPoint;

    public void Update(Vector3 castPoint, BodyPartCollider bodyPartCollider, RaycastHit raycastHit, float time)
    {
        Vector3? localPoint = null;
        Update(
            castPoint,
            bodyPartCollider,
            raycastHit,
            time,
            ref localPoint,
            raycastHit.colliderInstanceID == 0 || raycastHit.collider == null
        );
    }

    internal void Update(
        Vector3 castPoint,
        BodyPartCollider bodyPartCollider,
        RaycastHit raycastHit,
        float time,
        ref Vector3? localPoint,
        bool clear
    )
    {
        TimeLastChecked = time;
        LastRaycastHit = raycastHit;

        if (clear)
        {
            LastSuccessBodyPart = bodyPartCollider;
            localPoint ??= bodyPartCollider.transform.InverseTransformPoint(castPoint);
            _lastSuccessLocalPoint = localPoint.Value;
            TimeLastSuccess = time;
        }
    }

    public Vector3? GetSuccessPoint()
    {
        var collider = LastSuccessBodyPart;
        if (collider == null || collider.transform == null)
        {
            return null;
        }

        return collider.transform.TransformPoint(_lastSuccessLocalPoint);
    }
}
