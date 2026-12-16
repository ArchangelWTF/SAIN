using SAIN.Burst;
using UnityEngine;

namespace SAIN.Models.PlayerData;

public sealed class PlayerDistanceData
{
    public void Set(Vector3 position, PlayerPairDirection pair)
    {
        Position = position;
        Direction = pair.Direction;
        DirectionNormal = pair.DirectionNormal;
        Distance = pair.Distance;
    }

    public void Set(Vector3 origin, Vector3 position)
    {
        Position = position;
        Direction = position - origin;
        DirectionNormal = Direction.normalized;
        Distance = Direction.magnitude;
    }

    /// <summary>
    /// The Other Player's Position
    /// </summary>
    public Vector3 Position { get; private set; }

    /// <summary>
    /// Direction from the owner's position to the other player's position.
    /// </summary>
    public Vector3 Direction { get; private set; }

    /// <summary>
    /// Normalized Direction from the owner's position to the other player's position.
    /// </summary>
    public Vector3 DirectionNormal { get; private set; }

    /// <summary>
    /// Distance, in Meters, from The Owner to the Other Player.
    /// </summary>
    public float Distance { get; private set; }
}
