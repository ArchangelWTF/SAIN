using System.Collections;
using System.Collections.Generic;
using SAIN.Components.PlayerComponentSpace;
using SAIN.Extensions;
using SAIN.Models.PlayerData;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace SAIN.Components.BotControllerSpace.Classes.Raycasts;

public struct PlayerTickData(PlayerComponent inOwner)
{
    public readonly PlayerComponent currentOwner = inOwner;
    public readonly string OwnerProfileId = inOwner.ProfileId;
    public Vector3 OwnerViewPosition = inOwner.Transform.EyePosition;
    public Vector3 OwnerPosition = inOwner.Position;
    public Vector3 OwnerLookDirection = inOwner.LookDirection;

    public List<OtherPlayerData> OtherPlayerData = [];
#if SPT5_IL2CPP
    public PlayerDirectionData[] OtherPlayerDirectionData = [];
#else
    public NativeArray<PlayerDirectionData> OtherPlayerDirectionData = [];
#endif

    public void Prepare(PlayerComponent Owner)
    {
        OwnerViewPosition = Owner.Transform.EyePosition;
        OwnerPosition = Owner.Position;
        OwnerLookDirection = Owner.LookDirection;

        OtherPlayerData.Clear();
        List<OtherPlayerData> OtherPlayers = Owner.OtherPlayersData.DataList;
#if SPT5_IL2CPP
        System.Array.Resize(ref OtherPlayerDirectionData, OtherPlayers.Count);
#else
        OtherPlayerDirectionData = new NativeArray<PlayerDirectionData>(OtherPlayers.Count, Allocator.TempJob);
#endif
        for (int j = 0; j < OtherPlayers.Count; j++)
        {
            OtherPlayerData otherPlayer = OtherPlayers[j];
            OtherPlayerDirectionData[j] = otherPlayer.DistanceData.Data.GetUpdatedDirectionData(Owner, otherPlayer.OtherPlayerComponent);
            OtherPlayerData.Add(otherPlayer);
        }
    }

    public void Execute()
    {
        for (int i = 0; i < OtherPlayerDirectionData.Length; i++)
        {
            var data = OtherPlayerDirectionData[i];
            data.MainDirectionData.Update(OwnerPosition);
            data.MainDirectionData.UpdateDotProductAndCalcNormal(OwnerViewPosition, OwnerLookDirection);
            OtherPlayerDirectionData[i] = data;
        }
    }

    public void ReadData()
    {
        for (int i = 0; i < OtherPlayerDirectionData.Length; i++)
        {
            OtherPlayerData[i].DistanceData.SetPlayerDirectionData(OtherPlayerDirectionData[i]);
        }
        OtherPlayerData.Clear();
#if !SPT5_IL2CPP
        OtherPlayerDirectionData.Dispose();
#endif
    }
}

#if !SPT5_IL2CPP
public struct PlayerTickJob : IJobFor
{
    [ReadOnly]
    public NativeArray<PlayerTickData> Input;

    [WriteOnly]
    public NativeArray<PlayerTickData> Output;

    public void Execute(int index)
    {
        PlayerTickData Data = Input[index];
        Data.Execute();
        Output[index] = Data;
    }

    public void Dispose()
    {
        if (Input.IsCreated)
        {
            Input.Dispose();
        }

        if (Output.IsCreated)
        {
            Output.Dispose();
        }
    }
}

#endif

public class DirectionDataJob : BotManagerBase
{
#if !SPT5_IL2CPP
    private JobHandle _PlayerTickJobHandle;
    private PlayerTickJob _PlayerTickJob;
#endif
    private readonly List<PlayerTickData> _playerTickData = [];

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

            foreach (PlayerComponent playerComp in players)
            {
                if (playerComp != null && playerComp.OtherPlayersData != null)
                {
                    _playerTickData.Add(playerComp.GetPreparedTickData());
                }
            }

            int jobCount = _playerTickData.Count;
            if (jobCount > 0)
            {
#if SPT5_IL2CPP
                // Run the same calculation over managed snapshots before the next-frame publish.
                for (int i = 0; i < jobCount; i++)
                {
                    PlayerTickData data = _playerTickData[i];
                    data.Execute();
                    _playerTickData[i] = data;
                }

                yield return null;

                for (int i = 0; i < jobCount; i++)
                {
                    PlayerTickData data = _playerTickData[i];
                    data.ReadData();
                    if (data.currentOwner != null)
                        data.currentOwner.SetTickData(data);
                }
#else
                _PlayerTickJob = new()
                {
                    Input = new NativeArray<PlayerTickData>(jobCount, Allocator.TempJob),
                    Output = new NativeArray<PlayerTickData>(jobCount, Allocator.TempJob),
                };
                for (int i = 0; i < jobCount; i++)
                {
                    _PlayerTickJob.Input[i] = _playerTickData[i];
                }

                // schedule job and wait for next frame to read data
                _PlayerTickJobHandle = _PlayerTickJob.Schedule(jobCount, new JobHandle());

                yield return null;

                var handle = _PlayerTickJobHandle;
                if (!handle.IsCompleted)
                {
                    handle.Complete();
                }

                _PlayerTickJobHandle = handle;

                for (int i = 0; i < jobCount; i++)
                {
                    PlayerTickData data = _PlayerTickJob.Output[i];
                    data.ReadData();
                    data.currentOwner.SetTickData(data);
                }
                _PlayerTickJob.Dispose();
#endif
                _playerTickData.Clear();
            }
            yield return null;
        }
    }

    public void Dispose()
    {
#if !SPT5_IL2CPP
        _PlayerTickJobHandle.Complete();
        _PlayerTickJob.Dispose();
#endif
        _playerTickData.Clear();
    }
}
