using UnityEngine;
using UnityEngine.AI;

namespace SAIN.SAINComponent.SubComponents.CoverFinder;

public class PathData
{
    public NavMeshPath Path { get; private set; }
    public float PathLength { get; private set; }
    public int RoundedPathLength { get; private set; }
    public float TimeSinceLastUpdated
    {
        get { return Time.time - TimeLastUpdated; }
    }

    public float TimeLastUpdated { get; private set; }

    public void CalcPath(Vector3 origin, Vector3 destination)
    {
        CalcPath(origin, destination, null, out _);
    }

    // The analyzer consumes the corners immediately for both length and lane
    // checks. Never retain its scratch buffer on a published cover point.
    internal int CalcPath(Vector3 origin, Vector3 destination, Vector3[] scratch, out Vector3[] corners)
    {
        int count = 0;
        corners = null;
        Path ??= new NavMeshPath();
        Path.ClearCorners();
        NavMesh.CalculatePath(origin, destination, NavMesh.AllAreas, Path);
        if (Path.status == NavMeshPathStatus.PathComplete)
        {
            if (scratch != null)
            {
                count = Path.GetCornersNonAlloc(scratch);
            }

            if (scratch == null || count < 2 || count >= scratch.Length)
            {
                // Unity may have truncated a long route. Keep every corner,
                // including the last segment close to the threat.
                corners = Path.corners;
                count = corners.Length;
            }
            else
            {
                corners = scratch;
            }

            float length = 0f;
            for (int i = 1; i < count; i++)
            {
                length += (corners[i - 1] - corners[i]).magnitude;
            }
            PathLength = length;
            RoundedPathLength = Mathf.FloorToInt(PathLength);
        }
        else
        {
            PathLength = float.MaxValue;
            RoundedPathLength = int.MaxValue;
        }

        TimeLastUpdated = Time.time;
        return count;
    }
}
