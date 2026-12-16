using System.Collections;
using System.Collections.Generic;
using SAIN.SAINComponent.Classes.EnemyClasses;
using SAIN.Types.Jobs;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace SAIN.Components;

public class EnemyPlaceRaycastJob : BotManagerBase
{
    public struct CalcEnemyPlaceJob : IJobFor
    {
        [ReadOnly]
        public NativeArray<Vector3> PlacePositions;

        [ReadOnly]
        public NativeArray<Vector3> BotPositions;

        [ReadOnly]
        public NativeArray<Vector3> EnemyPositions;

        [WriteOnly]
        public NativeArray<float> PlaceDistancesToBot;

        [WriteOnly]
        public NativeArray<float> PlaceDistancesToEnemy;

        public void Execute(int index)
        {
            Vector3 EnemyPlace = PlacePositions[index];
            Vector3 BotPosition = BotPositions[index];
            Vector3 EnemyPosition = EnemyPositions[index];
            PlaceDistancesToBot[index] = (BotPosition - EnemyPlace).magnitude;
            PlaceDistancesToEnemy[index] = (EnemyPosition - EnemyPlace).magnitude;
        }

        public void Dispose()
        {
            if (PlacePositions.IsCreated)
            {
                PlacePositions.Dispose();
            }

            if (BotPositions.IsCreated)
            {
                BotPositions.Dispose();
            }

            if (EnemyPositions.IsCreated)
            {
                EnemyPositions.Dispose();
            }

            if (PlaceDistancesToBot.IsCreated)
            {
                PlaceDistancesToBot.Dispose();
            }

            if (PlaceDistancesToEnemy.IsCreated)
            {
                PlaceDistancesToEnemy.Dispose();
            }
        }
    }

    public EnemyPlaceRaycastJob(BotManagerComponent botcontroller)
        : base(botcontroller)
    {
        botcontroller.StartCoroutine(EnemyPlaceJobLoop());
    }

    private readonly WaitForSeconds _batchWait = new(0.1f);
    private readonly List<EnemyPlace> PlacesToCheck = new();
    private readonly List<(float ToBot, float ToEnemy)> _distances = new();
    private bool _raycastPending;
    private bool _disposed;

    private IEnumerator EnemyPlaceJobLoop()
    {
        yield return null;

        while (!_disposed)
        {
            if (BotController == null)
            {
                yield return null;
                continue;
            }

            var bots = BotController.BotSpawnController?.SAINBots;
            if (bots == null || bots.Count == 0)
            {
                yield return null;
                continue;
            }

            if (BotController.BotGame?.Status == EFT.GameStatus.Stopping)
            {
                yield return null;
                continue;
            }

            PlacesToCheck.Clear();
            foreach (BotComponent bot in bots)
            {
                if (bot?.BotActive == true)
                {
                    foreach (Enemy enemy in bot.EnemyController.EnemiesArray)
                    {
                        if (enemy?.EnemyKnown == true)
                        {
                            if (enemy.KnownPlaces.LastHeardPlace != null)
                            {
                                PlacesToCheck.Add(enemy.KnownPlaces.LastHeardPlace);
                            }

                            if (enemy.KnownPlaces.LastSeenPlace != null)
                            {
                                PlacesToCheck.Add(enemy.KnownPlaces.LastSeenPlace);
                            }

                            if (enemy.KnownPlaces.LastSquadHeardPlace != null)
                            {
                                PlacesToCheck.Add(enemy.KnownPlaces.LastSquadHeardPlace);
                            }

                            if (enemy.KnownPlaces.LastSquadSeenPlace != null)
                            {
                                PlacesToCheck.Add(enemy.KnownPlaces.LastSquadSeenPlace);
                            }
                        }
                    }
                }
            }

            int Count = PlacesToCheck.Count;
            if (Count == 0)
            {
                yield return null;
                continue;
            }

            _distances.Clear();
            _commands = new NativeArray<RaycastCommand>(Count, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            _hits = new NativeArray<RaycastHit>(Count, Allocator.TempJob);

            for (int i = 0; i < Count; i++)
            {
                EnemyPlace Place = PlacesToCheck[i];
                var owner = Place.PlaceData.Owner.Transform;
                Vector3 position = Place.Position;
                _distances.Add(
                    ((owner.Position - position).magnitude, (Place.PlaceData.OwnerEnemy.EnemyTransform.Position - position).magnitude)
                );
                Vector3 HeadPosition = owner.EyePosition;
                Vector3 PlacePosition = position + Vector3.up;
                _commands[i] = PathVisionJob.PathRay(HeadPosition, PlacePosition, new QueryParameters { layerMask = Mask });
            }

            RaycastJobHandle = RaycastCommand.ScheduleBatch(_commands, _hits, 32);
            _raycastPending = true;

            yield return null;
            if (_disposed)
            {
                yield break;
            }

            RaycastJobHandle.Complete();
            _raycastPending = false;

            for (int i = 0; i < Count; i++)
            {
                EnemyPlace Place = PlacesToCheck[i];
                if (Place != null)
                {
                    RaycastHit Hit = _hits[i];
                    Place.SetDistances(_distances[i].ToBot, _distances[i].ToEnemy, Place.PlaceData.Owner);
                    Place.SetVisibilityOfPlace(Hit.collider == null, Place.PlaceData.Owner);
                }
            }

            PlacesToCheck.Clear();
            _commands.Dispose();
            _hits.Dispose();
            yield return _batchWait;
        }
    }

    public void Dispose()
    {
        _disposed = true;
        if (_raycastPending)
        {
            RaycastJobHandle.Complete();
            _raycastPending = false;
        }

        PlacesToCheck.Clear();
        _distances.Clear();
        if (_commands.IsCreated)
        {
            _commands.Dispose();
        }

        if (_hits.IsCreated)
        {
            _hits.Dispose();
        }
    }

    private NativeArray<RaycastHit> _hits;
    private NativeArray<RaycastCommand> _commands;
    private JobHandle RaycastJobHandle;

    private readonly LayerMask Mask = LayersMaskController.HighPolyWithTerrainMaskAI;
}
