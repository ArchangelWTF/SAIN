using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace SAIN.Burst
{
    public struct PlayerPairDirection
    {
        public Vector3 Direction;
        public Vector3 DirectionNormal;
        public float Distance;
    }

    /// <summary>
    /// Fills a Count x Count matrix of directions between every pair of players. Row is the owner, column is the other player.
    /// </summary>
    [BurstCompile]
    public struct PlayerDirectionMatrixJob : IJobParallelFor
    {
        // Matches Vector3.normalized, which returns zero at or below this magnitude.
        private const float NORMALIZE_EPSILON = 1E-05f;

        [ReadOnly]
        public NativeArray<Vector3> Positions;

        public int Count;

        [WriteOnly]
        [NativeDisableParallelForRestriction]
        public NativeArray<PlayerPairDirection> Results;

        public void Execute(int owner)
        {
            float3 origin = Positions[owner];
            int row = owner * Count;
            for (int other = 0; other < Count; other++)
            {
                float3 direction = (float3)Positions[other] - origin;
                float distance = math.length(direction);
                Results[row + other] = new PlayerPairDirection
                {
                    Direction = direction,
                    DirectionNormal = distance > NORMALIZE_EPSILON ? direction / distance : float3.zero,
                    Distance = distance,
                };
            }
        }
    }
}
