using System.Collections.Generic;
using EFT;
using SAIN.SAINComponent.Classes;
using SAIN.SAINComponent.Classes.EnemyClasses;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace SAIN.Types.Jobs;

public struct RaycastJob : IRaycastJob, IBotRaycastJobSingleOwner, IBotRaycastJobSingleTarget
{
    public RaycastJob(Vector3[] Points, Vector3 ViewPosition, LayerMask InMask, IPlayer inOwner, IPlayer inTarget)
    {
        Owner = inOwner;
        Target = inTarget;
        TotalRaycasts = Points.Length;
        Mask = InMask;
        Hits = new NativeArray<RaycastHit>(Points.Length, Allocator.TempJob);
        Commands = CreateCommands(Points.Length, Points, ViewPosition, InMask);
    }

    public RaycastJob(List<Vector3> points, Vector3 ViewPosition, LayerMask InMask, IPlayer inOwner, IPlayer inTarget)
        : this(points, ViewPosition, InMask, inOwner, inTarget, false) { }

    internal RaycastJob(List<Vector3> points, Vector3 ViewPosition, LayerMask InMask, IPlayer inOwner, IPlayer inTarget, bool fullSegment)
    {
        Owner = inOwner;
        Target = inTarget;
        Mask = InMask;
        TotalRaycasts = points.Count;
        Points = points;
        Hits = new NativeArray<RaycastHit>(TotalRaycasts, Allocator.TempJob);
        Commands = CreateCommands(TotalRaycasts, Points, ViewPosition, InMask, fullSegment);
    }

    public RaycastJob(RandomDir[] Directions, Vector3 OriginPoint, LayerMask InMask, IPlayer inOwner, IPlayer inTarget)
    {
        Owner = inOwner;
        Target = inTarget;
        Mask = InMask;
        TotalRaycasts = Directions.Length;
        Hits = new NativeArray<RaycastHit>(TotalRaycasts, Allocator.TempJob);
        Commands = CreateCommands(Directions, OriginPoint, InMask);
    }

    public RaycastJob(List<RandomDir> Directions, Vector3 OriginPoint, LayerMask InMask, IPlayer inOwner, IPlayer inTarget)
    {
        Owner = inOwner;
        Target = inTarget;
        Mask = InMask;
        TotalRaycasts = Directions.Count;
        Hits = new NativeArray<RaycastHit>(TotalRaycasts, Allocator.TempJob);
        Commands = CreateCommands(Directions, OriginPoint, InMask);
    }

    public JobHandle Schedule(int MaxCommandsPerJob = 32)
    {
        Handle = RaycastCommand.ScheduleBatch(Commands, Hits, MaxCommandsPerJob);
        _IsScheduled = true;
        return Handle;
    }

    public void Complete()
    {
        var handle = Handle;
        if (!handle.IsCompleted)
        {
            handle.Complete();
        }

        Handle = handle;
    }

    public readonly bool IsCompleted
    {
        get { return Handle.IsCompleted; }
    }

    public readonly IPlayer Owner { get; }
    public readonly IPlayer Target { get; }
    public readonly bool IsCreated
    {
        get { return Hits.IsCreated || Commands.IsCreated; }
    }

    public readonly int TotalRaycasts { get; }
    public readonly bool IsScheduled
    {
        get { return !IsCompleted && _IsScheduled; }
    }

    public LayerMask Mask { get; }
    public NativeArray<RaycastHit> Hits { get; }
    public NativeArray<RaycastCommand> Commands { get; }
    public JobHandle Handle { get; private set; }

    public void Dispose()
    {
        if (!IsCompleted)
        {
            Complete();
        }

        if (Hits.IsCreated)
        {
            Hits.Dispose();
        }

        if (Commands.IsCreated)
        {
            Commands.Dispose();
        }
    }

    public int OffsetCount;
    private bool _IsScheduled;
    internal List<Vector3> Points;

    private static NativeArray<RaycastCommand> CreateCommands(int Count, Vector3[] Points, Vector3 ViewPosition, LayerMask Mask)
    {
        var Result = new NativeArray<RaycastCommand>(Count, Allocator.TempJob);
        for (int i = 0; i < Count; i++)
        {
            Vector3 Direction = Points[i] - ViewPosition;
            Result[i] = new RaycastCommand(
                ViewPosition,
                Direction.normalized,
                new QueryParameters { layerMask = Mask },
                Direction.magnitude
            );
        }
        return Result;
    }

    private static NativeArray<RaycastCommand> CreateCommands(int Count, List<Vector3> Points, Vector3 ViewPosition, LayerMask Mask, bool fullSegment)
    {
        var Result = new NativeArray<RaycastCommand>(Count, Allocator.TempJob);
        for (int i = 0; i < Count; i++)
        {
            Result[i] = PathVisionJob.PathRay(ViewPosition, Points[i], new QueryParameters { layerMask = Mask }, fullSegment);
        }
        return Result;
    }

    private static NativeArray<RaycastCommand> CreateCommands(RandomDir[] Points, Vector3 ViewPosition, LayerMask Mask)
    {
        int Count = Points.Length;
        var Result = new NativeArray<RaycastCommand>(Count, Allocator.TempJob);
        for (int i = 0; i < Count; i++)
        {
            RandomDir Direction = Points[i];
            Result[i] = new RaycastCommand(
                ViewPosition,
                Direction.DirectionNormal,
                new QueryParameters { layerMask = Mask },
                Direction.Magnitude
            );
        }
        return Result;
    }

    private static NativeArray<RaycastCommand> CreateCommands(List<RandomDir> Points, Vector3 ViewPosition, LayerMask Mask)
    {
        int Count = Points.Count;
        var Result = new NativeArray<RaycastCommand>(Count, Allocator.TempJob);
        for (int i = 0; i < Count; i++)
        {
            RandomDir Direction = Points[i];
            Result[i] = new RaycastCommand(
                ViewPosition,
                Direction.DirectionNormal,
                new QueryParameters { layerMask = Mask },
                Direction.Magnitude
            );
        }
        return Result;
    }
}

public struct PathVisionJob
{
    internal static RaycastCommand PathRay(Vector3 origin, Vector3 target, QueryParameters query, bool fullSegment)
    {
        Vector3 delta = target - origin;
        if (!fullSegment) return new RaycastCommand(origin, delta, query, 1f);
        float distance = delta.magnitude;
        return new RaycastCommand(origin, distance > 0 ? delta / distance : Vector3.zero, query, distance);
    }

    public PathVisionJob(BotVisiblePathNode[] allPathNodes, int nodeCount, Vector3 origin, Enemy enemy, QueryParameters queryParameters)
    {
        Enemy = enemy;
        bool fullSegment = TacticalRoleScope.OwnsNativeCorrections(enemy?.Bot);
        NativeArray<RaycastCommand> commands = new(nodeCount, Allocator.TempJob);
        for (int i = 0; i < nodeCount; i++)
        {
            commands[i] = PathRay(origin, allPathNodes[i].Point, queryParameters, fullSegment);
        }
        Commands = commands;
        Hits = new NativeArray<RaycastHit>(nodeCount, Allocator.TempJob);
    }

    public PathVisionJob(List<BotVisiblePathNode> nodes, Vector3 origin, Enemy enemy, QueryParameters queryParameters)
    {
        Enemy = enemy;
        int nodeCount = nodes.Count;
        bool fullSegment = TacticalRoleScope.OwnsNativeCorrections(enemy?.Bot);
        NativeArray<RaycastCommand> commands = new(nodeCount, Allocator.TempJob);
        for (int i = 0; i < nodeCount; i++)
        {
            commands[i] = PathRay(origin, nodes[i].Point, queryParameters, fullSegment);
        }
        Commands = commands;
        Hits = new NativeArray<RaycastHit>(nodeCount, Allocator.TempJob);
    }

    public readonly Enemy Enemy { get; }

    public JobHandle Handle { get; set; } = default;
    public NativeArray<RaycastHit> Hits { get; private set; }
    public NativeArray<RaycastCommand> Commands { get; private set; }

    public void Dispose()
    {
        if (!Handle.IsCompleted)
        {
            Handle.Complete();
        }

        if (Hits.IsCreated)
        {
            Hits.Dispose();
        }

        if (Commands.IsCreated)
        {
            Commands.Dispose();
        }
    }
}
