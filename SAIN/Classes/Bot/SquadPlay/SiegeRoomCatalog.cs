#nullable enable
using System.Collections.Generic;
using System.Reflection;
using Audio.SpatialSystem;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace SAIN.SAINComponent.Classes.SquadPlay;

internal sealed class SiegeRoomCatalog
{
    // EFT retains its initialized rooms even when unloading one additive group clears AllCrossGroups.
    private static readonly FieldInfo? StorageField = typeof(SpatialAudioSystem).GetField(
        "_audioRoomStorage",
        BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public
    );

    private readonly List<(List<SpatialAudioRoom>? Rooms, int Count)> sources = new();
    private readonly HashSet<SpatialAudioRoom> rooms = new();
    private int scenes = -1;
    internal int Revision { get; private set; }

    internal bool HasValidatedRooms
    {
        get { return sources.Count > 0 && sources[0].Count > 0; }
    }

    internal void Clear()
    {
        sources.Clear();
        rooms.Clear();
        scenes = -1;
        Revision++;
    }

    internal bool Refresh()
    {
        var system = SpatialAudioSystem.Instance;
        var storage = system == null ? null : StorageField?.GetValue(system) as AudioRoomStorage;
        var validated = storage?._validSpatialAudioRooms;
        var groups = SpatialAudioCrossSceneGroup.AllCrossGroups;
        int sceneCount = SceneManager.sceneCount;
        bool changed = scenes != sceneCount || sources.Count != groups.Count + 1 || !Matches(0, validated);
        for (int i = 0; !changed && i < groups.Count; i++)
        {
            var group = groups[i];
            changed = !Matches(i + 1, group == null ? null : group.AudioRooms);
        }
        if (!changed)
        {
            return false;
        }

        sources.Clear();
        rooms.Clear();
        AddSource(validated);
        foreach (var group in groups)
        {
            AddSource(group == null ? null : group.AudioRooms);
        }
        scenes = sceneCount;
        Revision++;
        return true;
    }

    // The same room can be in both EFT registries. Visit its geometry once per lookup.
    private void AddSource(List<SpatialAudioRoom>? source)
    {
        sources.Add((source, source?.Count ?? 0));
        if (source != null)
        {
            foreach (var room in source)
            {
                if (room is not null)
                {
                    rooms.Add(room);
                }
            }
        }
    }

    private bool Matches(int index, List<SpatialAudioRoom>? rooms)
    {
        return ReferenceEquals(sources[index].Rooms, rooms) && sources[index].Count == (rooms?.Count ?? 0);
    }

    internal SpatialAudioRoom? RoomAt(Vector3 point)
    {
        SpatialAudioRoom? best = null;
        SpatialAudioRoom? edge = null;
        foreach (var room in rooms)
        {
            if (room == null || !room.IsValid || room.IsOutdoor)
            {
                continue;
            }
            if (!SiegeBuilding.Contains(room, point))
            {
                // Keep the observed X/Z. Accept a torso or waist point in a clipped room volume,
                // but never guess an adjacent room through a wall.
                if (
                    best == null
                    && (SiegeBuilding.Contains(room, point + Vector3.up * .45f) || SiegeBuilding.Contains(room, point - Vector3.up * .45f))
                    && room.gameObject.activeInHierarchy
                    && (edge == null || room.RoomSize < edge.RoomSize)
                )
                {
                    edge = room;
                }
                continue;
            }
            if (!room.gameObject.activeInHierarchy)
            {
                continue;
            }
            // Unity's previous scene query returned rooms in instance ID order.
            if (
                best == null
                || room.RoomSize < best.RoomSize
                || (room.RoomSize == best.RoomSize && room.GetInstanceID() < best.GetInstanceID())
            )
            {
                best = room;
            }
        }
        if (best != null || edge != null)
        {
            return best ?? edge;
        }

        // A position on the mesh boundary can fall just outside a clipped
        // volume. Only bridge a narrow, unobstructed gap on this floor.
        var feet = point - Vector3.up;
        SpatialAudioRoom? candidate = null;
        foreach (var room in rooms)
        {
            if (room == null || !room.IsValid || !room.gameObject.activeInHierarchy || room.Bounds.SqrDistance(point) > .3f * .3f)
            {
                continue;
            }
            if (room.IsOutdoor)
            {
                if (SiegeBuilding.Contains(room, point))
                {
                    return null;
                }
                continue;
            }
            if (room.Colliders == null)
            {
                continue;
            }
            foreach (var box in room.Colliders)
            {
                if (box == null || !box.enabled)
                {
                    continue;
                }
                var closest = box.ClosestPoint(point);
                var delta = closest - point;
                if (!SiegePortalShape.NearRoomEdge(delta.x * delta.x + delta.z * delta.z, delta.y, false))
                {
                    continue;
                }
                var inside = closest + (box.transform.TransformPoint(box.center) - closest).normalized * .06f;
                if (!NavMesh.SamplePosition(inside - Vector3.up, out var hit, .16f, NavMesh.AllAreas))
                {
                    continue;
                }
                var torso = hit.position + Vector3.up;
                delta = torso - point;
                if (
                    !SiegeBuilding.Contains(room, torso)
                    || !SiegePortalShape.NearRoomEdge(
                        delta.x * delta.x + delta.z * delta.z,
                        delta.y,
                        NavMesh.Raycast(feet, hit.position, out _, NavMesh.AllAreas)
                            || Physics.Linecast(point, torso, LayersMaskController.HighPolyWithTerrainMask, QueryTriggerInteraction.Ignore)
                    )
                )
                {
                    continue;
                }
                if (candidate != null && candidate != room)
                {
                    return null;
                }
                candidate = room;
                break;
            }
        }
        return candidate;
    }
}
