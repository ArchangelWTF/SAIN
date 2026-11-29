using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

namespace SAIN.Helpers;

public static class NavMeshHelpers
{
    public static bool IsStraightPathBlocked(Vector3 from, Vector3 to, out NavMeshHit hit, int areas)
    {
#if SPT5_IL2CPP
        // This player exports CalculatePath and SamplePosition. The static Raycast
        // overload is stripped. Keep corners on the same walkable segment.
        if (TryStraightEndpoint(from, to, areas, out hit)) return false;
        var blocked = 1f;
        var reachable = 0f;
        var lastPosition = from;
        for (int step = 0; step < 4; step++)
        {
            var middle = (reachable + blocked) * 0.5f;
            if (TryStraightEndpoint(from, Vector3.Lerp(from, to, middle), areas, out var sample))
            {
                reachable = middle;
                lastPosition = sample.position;
            }
            else blocked = middle;
        }
        hit = new NavMeshHit { position = lastPosition, distance = Vector3.Distance(from, lastPosition), hit = true };
        return true;
#else
        return NavMesh.Raycast(from, to, out hit, areas);
#endif
    }

#if SPT5_IL2CPP
    // SAIN movement decisions run on Unity's main thread.
    private static NavMeshPath straightPath;

    private static bool TryStraightEndpoint(Vector3 from, Vector3 to, int areas, out NavMeshHit endpoint)
    {
        if (!NavMesh.SamplePosition(to, out endpoint, 0.25f, areas)) return false;
        straightPath ??= new NavMeshPath();
        if (!NavMesh.CalculatePath(from, endpoint.position, areas, straightPath)
            || straightPath.status != NavMeshPathStatus.PathComplete) return false;
        var corners = straightPath.corners;
        if (corners.Length == 0) return false;
        var segment = endpoint.position - from;
        segment.y = 0;
        var squaredLength = segment.sqrMagnitude;
        for (int index = 1; index < corners.Length - 1; index++)
        {
            var offset = corners[index] - from;
            offset.y = 0;
            var t = squaredLength > 0 ? Mathf.Clamp01(Vector3.Dot(offset, segment) / squaredLength) : 0;
            if ((offset - segment * t).sqrMagnitude > 0.01f) return false;
        }
        return true;
    }
#endif

    public static bool DoesCompletePathExist(Vector3 sourcePosition, Vector3 targetPosition)
    {
        NavMeshPath path = new();
        return NavMesh.CalculatePath(sourcePosition, targetPosition, -1, path) && (path.status == NavMeshPathStatus.PathComplete);
    }

    public static Vector3? GetNearbyNavMeshPoint(Vector3 testPoint, float radius)
    {
        if (NavMesh.SamplePosition(testPoint, out var hit, radius, -1))
        {
            return hit.position;
        }

        return null;
    }

    public static IEnumerable<Vector3> GetNavMeshTestPoints(this BoxCollider collider, float radius, float densityFactor)
    {
        // The Bounds for exfiltration colliders are junk in EFT, so we need to regenerate them here
        Bounds colliderBounds = new(collider.transform.position, collider.size);

        IEnumerable<Vector3> colliderTestPoints = GetNavMeshTestPoints(colliderBounds, radius, densityFactor);
        return colliderTestPoints;
    }

    public static IEnumerable<Vector3> GetNavMeshTestPoints(this Bounds bounds, float radius, float densityFactor)
    {
        float minExtent = Math.Min(Math.Min(bounds.size.x, bounds.size.x), bounds.size.x) / 2;
        if (minExtent < radius)
        {
#if DEBUG
            Logger.LogError($"Radius {radius} is smaller than min bounds extent {minExtent} of size {bounds.size}");
#endif

            return Enumerable.Empty<Vector3>();
        }

        // Determine the number of points to place on each axis
        int widthCount = (int)Math.Max(1, Math.Ceiling((bounds.size.x - (radius * 2)) * densityFactor / (2 * radius)));
        int lengthCount = (int)Math.Max(1, Math.Ceiling((bounds.size.z - (radius * 2)) * densityFactor / (2 * radius)));
        int heightCount = (int)Math.Max(1, Math.Ceiling((bounds.size.y - (radius * 2)) * densityFactor / (2 * radius)));

        // Determine the spacing of the points on each axis
        float widthSpacing = Math.Max(0, (bounds.size.x - (radius * 2)) / widthCount);
        float lengthSpacing = Math.Max(0, (bounds.size.z - (radius * 2)) / lengthCount);
        float heightSpacing = Math.Max(0, (bounds.size.y - (radius * 2)) / heightCount);

        // Create a 3D mesh of points within the bounds
        List<Vector3> testPoints = new();
        Vector3 origin = new(bounds.min.x + radius, bounds.min.y + radius, bounds.min.z + radius);
        for (int x = 0; x <= widthCount; x++)
        {
            for (int y = 0; y <= heightCount; y++)
            {
                for (int z = 0; z <= lengthCount; z++)
                {
                    testPoints.Add(
                        new Vector3(origin.x + (widthSpacing * x), origin.y + (heightSpacing * y), origin.z + (lengthSpacing * z))
                    );
                }
            }
        }

        return testPoints;
    }
}
