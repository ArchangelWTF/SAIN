using UnityEngine;
using UnityEngine.AI;

namespace SAIN.Models.PlayerData;

public sealed class PlayerNavData
{
    public EPlayerNavMeshDistance Status { get; set; }

    /// <summary>
    /// Player Position with y Value set to the navmesh they are on.
    /// </summary>
    public Vector3 Position { get; set; }

    /// <summary>
    /// Last Successful NavMesh Sample Position.
    /// </summary>
    public NavMeshHit LastValidHit { get; set; }

    internal Vector3 LastOnNavMeshPosition { get; set; }

    public float TimeLastOnNavMesh { get; set; }
    public bool IsOnNavMesh { get; set; }
    internal bool OffSampleEdge { get; private set; }

    internal void UpdateSampleEdge(bool sampled, float deltaX, float deltaZ)
    {
        float threshold = OffSampleEdge ? .25f : .35f;
        OffSampleEdge = sampled && deltaX * deltaX + deltaZ * deltaZ > threshold * threshold;
    }

    public float NextCheckTime { get; set; }
}
