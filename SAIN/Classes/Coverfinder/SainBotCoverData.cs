using System.Collections.Generic;
using UnityEngine;

namespace SAIN.SAINComponent.SubComponents.CoverFinder;

public class SainBotCoverData()
{
    public List<CoverPoint> CoverPoints { get; } = [];
    public List<SainBotColliderData> ValidCollidersList { get; } = [];

    private const int PRELLOCATED_SIZE = 500;
    private readonly Collider[] _preAllocatedColliderArray = new Collider[PRELLOCATED_SIZE];
    private readonly HashSet<Collider> validCollidersHashSet = [];

    /// <returns>Number of valid colliders found in query</returns>
    public int OverlapBoxAndFilter(BotColliderQueryParams parameters)
    {
        int hits = Physics.OverlapBoxNonAlloc(
            parameters.origin,
            parameters.halfExtents,
            _preAllocatedColliderArray,
            Quaternion.identity,
            parameters.mask
        );
        for (int i = 0; i < hits; i++)
        {
            Collider collider = _preAllocatedColliderArray[i];
            _preAllocatedColliderArray[i] = null;
            // Existing entries stay eligible until HandleLists removes them by distance.
            if (collider == null || validCollidersHashSet.Contains(collider))
            {
                continue;
            }

            if (!FitsCoverBounds(collider.bounds.size, parameters.minColliderSize, parameters.maxColliderSize))
            {
                continue;
            }

            if (_excludedColliderNames.Contains(collider.transform?.parent?.name))
            {
                continue;
            }

            validCollidersHashSet.Add(collider);
            ValidCollidersList.Add(new SainBotColliderData(collider));
        }

        return ValidCollidersList.Count;
    }

    public void HandleLists(Vector3 origin)
    {
        const int MIN_COLLIDERS = 30;
        const float MAX_DISTANCE = 50f;

        if (!UpdateColliderDistances(ValidCollidersList, origin))
        {
            SortCollidersByDistance(ValidCollidersList, origin);
        }

        ClearCollidersOverDistance(ValidCollidersList, validCollidersHashSet, MAX_DISTANCE, MIN_COLLIDERS);
        //Logger.LogDebug($"Currently {ValidCollidersList.Count} valid colliders");
    }

    // A run of failed candidates never yields to Unity. Use the same positions,
    // clock and ownership for the run, then refresh them after each yield.
    internal int NextCandidate(int index, float now, Vector3 origin, Vector3 target, ref int checks)
    {
        while (index < ValidCollidersList.Count)
        {
            var data = ValidCollidersList[index];
            if (data.Collider != null)
            {
                checks++;
                if (data.CoverPoint != null || !data.ShallSkipRetry(now, origin, target))
                {
                    break;
                }
            }
            index++;
        }

        return index;
    }

    private static bool UpdateColliderDistances(List<SainBotColliderData> list, Vector3 origin)
    {
        float next = float.PositiveInfinity;
        bool strictlyOrdered = true;
        for (int i = list.Count - 1; i >= 0; i--)
        {
            SainBotColliderData data = list[i];
            if (data.Collider == null)
            {
                list.RemoveAt(i);
            }
            else
            {
                // A long wall is near when its closest side is, wherever its pivot is
                data.SqrMagnitude = data.Bounds.SqrDistance(origin);
                // Preserve List.Sort's tie ordering whenever two distances compare equal.
                strictlyOrdered &= data.SqrMagnitude < next;
                next = data.SqrMagnitude;
                list[i] = data;
            }
        }

        return strictlyOrdered;
    }

    public static void ClearCollidersOverDistance(List<SainBotColliderData> list, HashSet<Collider> hashSet, float maxDistance, int min)
    {
        if (list.Count <= min)
        {
            return;
        }

        float distSqr = maxDistance * maxDistance;
        for (int i = list.Count - 1; i >= 0; i--)
        {
            SainBotColliderData data = list[i];
            if (data.SqrMagnitude > distSqr)
            {
                hashSet.Remove(data.Collider);
                list.RemoveAt(i);
            }
        }
    }

    public static void SortCollidersByDistance(List<SainBotColliderData> list, Vector3 origin)
    {
        list.Sort((x, y) => x.SqrMagnitude.CompareTo(y.SqrMagnitude));
    }

    private static bool FitsCoverBounds(Vector3 size, Vector3 min, Vector3 max)
    {
        if (size.x > max.x || size.y > max.y || size.z > max.z)
        {
            return false;
        }

        return !(size.y < min.y || (size.x < min.x && size.z < min.z));
    }

    /// <summary>
    /// Manual collection of collider names that are known to be problematic or not useful for cover finding.
    /// </summary>
    private static readonly HashSet<string> _excludedColliderNames =
    [
        "metall_fence_2",
        "metallstolb",
        "stolb",
        "fonar_stolb",
        "fence_grid",
        "metall_fence_new",
        "ladder_platform",
        "frame_L",
        "frame_small_collider",
        "bump2x_p3_set4x",
        "bytovka_ladder",
        "sign",
        "sign17_lod",
        "ograda1",
        "ladder_metal",
    ];

    public struct BotColliderQueryParams
    {
        public Vector3 halfExtents;
        public Vector3 origin;
        public LayerMask mask;
        public Vector3 minColliderSize;
        public Vector3 maxColliderSize;
    }
}
