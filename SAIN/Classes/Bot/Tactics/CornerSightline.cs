using UnityEngine;

namespace SAIN.SAINComponent.Classes.Tactics;

internal static class CornerSightline
{
    internal static Vector3 PastCorner(Vector3 root, Vector3 corner, Vector3 known, Vector3 forward)
    {
        var aim = corner;
        var beyond = Vector3.ProjectOnPlane(known - corner, Vector3.up);
        if (beyond.magnitude > .5f)
        {
            aim += Vector3.ClampMagnitude(beyond, 1f);
        }

        var approach = Vector3.ProjectOnPlane(corner - root, Vector3.up);
        var contact = known - root;
        float side = approach.x * contact.z - approach.z * contact.x;
        if (approach.magnitude > .5f && Mathf.Abs(side) > .01f)
        {
            var lateral = new Vector3(-approach.z, 0f, approach.x).normalized;
            aim += lateral * Mathf.Sign(side) * Mathf.Clamp(approach.magnitude * .3f, .6f, 1.5f);
        }

        return ClampPitch(root, aim + Vector3.up * 1.3f, forward);
    }

    internal static Vector3 ClampPitch(Vector3 from, Vector3 target, Vector3 forward, float maxDeg = 10f)
    {
        Vector3 d = target - from;
        Vector3 flat = new(d.x, 0f, d.z);
        float h = flat.magnitude;
        if (h < 0.3f)
        {
            // Right under / over the point: nothing sensible to aim at up there - keep looking ahead, level.
            Vector3 f = new(forward.x, 0f, forward.z);
            return from + (f.sqrMagnitude > 0.001f ? f.normalized : Vector3.forward) * 2f;
        }

        float maxRise = Mathf.Max(h, 1.5f) * Mathf.Tan(maxDeg * Mathf.Deg2Rad);
        return new Vector3(target.x, from.y + Mathf.Clamp(d.y, -maxRise, maxRise), target.z);
    }
}
