using System.Collections.Generic;
using EFT;
using SAIN.Models.PlayerData;
using SAIN.Types.Jobs;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace SAIN.Components.PlayerComponentSpace;

public class OtherPlayerData(string id, PlayerComponent Component)
{
    public readonly string ProfileId = id;
    public readonly PlayerComponent OtherPlayerComponent = Component;

    public PlayerDistanceData DistanceData { get; } = new PlayerDistanceData();

    private OtherPlayerLoSData _loSData;
    private bool _disposed;

    // Keep the public API for other mods without allocating two persistent arrays for every player pair.
    public OtherPlayerLoSData LoSData
    {
        get
        {
            if (_disposed)
            {
                throw new System.ObjectDisposedException(nameof(OtherPlayerData));
            }

            return _loSData ??= new OtherPlayerLoSData(OtherPlayerComponent.Player);
        }
    }

    public bool IsInHearingRadius_Footsteps
    {
        get { return DistanceData.Distance <= 100.0f; }
    }

    public bool IsInHearingRadius_GunFire
    {
        get { return DistanceData.Distance <= 500.0f; }
    }

    public void Dispose()
    {
        _disposed = true;
        _loSData?.Dispose();
        _loSData = null;
    }
}

public class OtherPlayerLoSData
{
    private JobHandle _pendingRaycasts;

    public NativeArray<RaycastCommand> RaycastCommands { get; private set; }
    public NativeArray<RaycastHit> RaycastHits { get; private set; }
    public BodyColliderLoSData[] RaycastArray { get; private set; }
    public BodyPartCollider[] BodyPartColliders { get; }

    public OtherPlayerLoSData(Player player)
    {
        var parts = player.PlayerBones.BodyPartCollidersDictionary;
        foreach (var part in parts)
        {
            if (part.Value != null)
            {
                _bodyPartColliders.Add(part.Value);
                _bodyPartColliderTypes.Add(part.Key);
            }
            else
            {
                Logger.LogWarning($"Player {player.name} has a null BodyPartCollider for {part.Key}");
            }
        }

        int count = _bodyPartColliders.Count;
        RaycastCommands = new NativeArray<RaycastCommand>(count, Allocator.Persistent);
        RaycastHits = new NativeArray<RaycastHit>(count, Allocator.Persistent);

        RaycastArray = new BodyColliderLoSData[count];
        for (int i = 0; i < count; i++)
        {
            RaycastArray[i] = new BodyColliderLoSData
            {
                BodyPartColliderType = _bodyPartColliders[i].BodyPartColliderType,
                PartType = _bodyPartColliders[i].BodyPartType,
                TimeLastLineofSightSuccess = -1f,
                TimeLastCanShootSuccess = -1f,
            };
        }

        BodyPartColliders = [.. _bodyPartColliders];

        if (Logger.DebugEnabled)
        {
            Logger.LogDebug($"Found [{BodyPartColliders.Length}] Parts for [{player.name}]");
        }

        _bodyPartColliders.Clear();
        _bodyPartColliderTypes.Clear();
    }

    public JobHandle ScheduleRaycasts(Vector3 origin, QueryParameters queryParams)
    {
        _pendingRaycasts.Complete();
        var commands = RaycastCommands;
        var hits = RaycastHits;
        int count = RaycastArray.Length;
        for (int i = 0; i < count; i++)
        {
            commands[i] = PathVisionJob.PathRay(origin, BodyPartColliders[i].Center, queryParams);
            hits[i] = default;
        }

        RaycastCommands = commands;
        RaycastHits = hits;
        _pendingRaycasts = RaycastCommand.ScheduleBatch(commands, hits, count);
        return _pendingRaycasts;
    }

    public void ReadLoSRaycastResults()
    {
        _pendingRaycasts.Complete();
        var resultsCache = RaycastArray;
        for (int i = 0; i < RaycastHits.Length; i++)
        {
            RaycastHit hit = RaycastHits[i];
            if (hit.collider == null)
            {
                //resultsCache[i].LastSuccessCastPoint = castPoint;
                resultsCache[i].TimeLastLineofSightSuccess = Time.time;
            }
        }

        RaycastArray = resultsCache;
    }

    public void ReadVisionRaycastResults()
    {
        _pendingRaycasts.Complete();
        var resultsCache = RaycastArray;
        for (int i = 0; i < RaycastHits.Length; i++)
        {
            RaycastHit hit = RaycastHits[i];
            if (hit.collider == null)
            {
                //resultsCache[i].LastSuccessCastPoint = castPoint;
                resultsCache[i].TimeLastVisibleSuccess = Time.time;
            }
        }

        RaycastArray = resultsCache;
    }

    public void ReadShootRaycastResults()
    {
        _pendingRaycasts.Complete();
        var resultsCache = RaycastArray;
        for (int i = 0; i < RaycastHits.Length; i++)
        {
            RaycastHit hit = RaycastHits[i];
            if (hit.collider == null)
            {
                //resultsCache[i].LastSuccessCastPoint = castPoint;
                resultsCache[i].TimeLastCanShootSuccess = Time.time;
            }
        }

        RaycastArray = resultsCache;
    }

    public void Dispose()
    {
        _pendingRaycasts.Complete();
        if (RaycastCommands.IsCreated)
        {
            RaycastCommands.Dispose();
            RaycastCommands = default;
        }

        if (RaycastHits.IsCreated)
        {
            RaycastHits.Dispose();
            RaycastHits = default;
        }
    }

    private static List<BodyPartCollider> _bodyPartColliders = [];
    private static List<EBodyPartColliderType> _bodyPartColliderTypes = [];
}

public struct BodyColliderLoSData
{
    public EBodyPartColliderType BodyPartColliderType;
    public EBodyPart PartType;
    public float TimeLastLineofSightSuccess;
    public float TimeLastVisibleSuccess;
    public float TimeLastCanShootSuccess;
    public Vector3 LastSuccessCastPoint;
}
