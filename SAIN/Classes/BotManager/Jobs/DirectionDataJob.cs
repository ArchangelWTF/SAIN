using System.Collections;
using System.Collections.Generic;
using SAIN.Burst;
using SAIN.Components.PlayerComponentSpace;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace SAIN.Components.BotControllerSpace.Classes.Raycasts;

public class DirectionDataJob : BotManagerBase
{
    private readonly List<PlayerComponent> _players = [];
    private NativeArray<Vector3> _positions;
    private NativeArray<PlayerPairDirection> _results;
    private JobHandle _handle;

    public DirectionDataJob(BotManagerComponent botController)
        : base(botController)
    {
        botController.StartCoroutine(DirectionDataJobLoop());
    }

    private IEnumerator DirectionDataJobLoop()
    {
        yield return null;
        while (GameWorldComponent.Instance != null)
        {
            var players = GameWorldComponent.Instance.PlayerTracker?.AlivePlayerArray;
            if (players == null || players.Count <= 1)
            {
                yield return null;
                continue;
            }

            int count = GatherPositions(players);
            if (count > 0)
            {
                _handle = new PlayerDirectionMatrixJob
                {
                    Positions = _positions,
                    Count = count,
                    Results = _results,
                }.Schedule(count, 1);
                JobHandle.ScheduleBatchedJobs();

                // schedule job and wait for next frame to read data
                yield return null;

                _handle.Complete();
                ApplyResults(count);
            }

            yield return null;
        }
    }

    private int GatherPositions(HashSet<PlayerComponent> players)
    {
        _players.Clear();
        foreach (PlayerComponent player in players)
        {
            if (player != null && player.OtherPlayersData != null)
            {
                player.DirectionMatrixIndex = _players.Count;
                _players.Add(player);
            }
        }

        int count = _players.Count;
        EnsureCapacity(count);
        for (int i = 0; i < count; i++)
        {
            _positions[i] = _players[i].Position;
        }

        return count;
    }

    private void ApplyResults(int count)
    {
        for (int i = 0; i < count; i++)
        {
            PlayerComponent owner = _players[i];
            List<OtherPlayerData> others = owner?.OtherPlayersData?.DataList;
            if (others == null)
            {
                continue;
            }

            int row = i * count;
            Vector3 ownerPosition = _positions[i];
            for (int j = 0; j < others.Count; j++)
            {
                PlayerComponent other = others[j].OtherPlayerComponent;
                if (other == null)
                {
                    continue;
                }

                // Players outside this pass, such as ones not yet in the alive list, fall back to a direct calculation.
                int index = other.DirectionMatrixIndex;
                if (index >= 0 && index < count && _players[index] == other)
                {
                    others[j].DistanceData.Set(_positions[index], _results[row + index]);
                }
                else
                {
                    others[j].DistanceData.Set(ownerPosition, other.Position);
                }
            }
        }

        _players.Clear();
    }

    private void EnsureCapacity(int count)
    {
        if (_positions.IsCreated && _positions.Length >= count)
        {
            return;
        }

        DisposeArrays();
        int capacity = Mathf.NextPowerOfTwo(Mathf.Max(count, 32));
        _positions = new NativeArray<Vector3>(capacity, Allocator.Persistent);
        _results = new NativeArray<PlayerPairDirection>(capacity * capacity, Allocator.Persistent);
    }

    private void DisposeArrays()
    {
        if (_positions.IsCreated)
        {
            _positions.Dispose();
        }

        if (_results.IsCreated)
        {
            _results.Dispose();
        }
    }

    public void Dispose()
    {
        _handle.Complete();
        DisposeArrays();
    }
}
