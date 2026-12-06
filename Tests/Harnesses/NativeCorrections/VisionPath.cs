using System.Numerics;

internal partial class VisionPath
{
    private Vector3[] _pathCorners = new Vector3[64];
    private const int MAX_PATH_CORNERS = 128;
    private readonly Source PathToEnemy = new();
    private int PathCornerCount;
    private sealed class Source
    {
        internal int Reported;
        internal int GetCornersNonAlloc(Vector3[] buffer) => Reported;
    }

    private struct PathVisibilityConfig
    {
        public float maxPathLength, distanceBetweenPoints, spacing;
        public int stackHeight;
        public Vector3 startHeightOffset, heightStep;
    }

    private readonly record struct BotVisiblePathNode(Vector3 Point, int From, int To);
    private static class Mathf { internal static int FloorToInt(float x) => (int)MathF.Floor(x); }

    internal static int Check()
    {
        var path = new VisionPath();
        Array.Fill(path._pathCorners, new Vector3(1000, 1000, 1000));
        path._pathCorners[0] = Vector3.Zero;
        path._pathCorners[1] = Vector3.UnitX;
        path._pathCorners[2] = new Vector3(1,3,0);
        path.PathToEnemy.Reported = 3;
        path.CacheCorners();
        var config = new PathVisibilityConfig { maxPathLength=2, stackHeight=1, spacing=1,
            distanceBetweenPoints=1, startHeightOffset=Vector3.Zero, heightStep=Vector3.UnitY };
        var nodes = new BotVisiblePathNode[16];
        Array.Fill(nodes, new BotVisiblePathNode(Vector3.UnitZ, 9, 10));
        float Length(out int count) => CalcPathLengthCreateVisionNodes(config, nodes, path._pathCorners,
            path.PathCornerCount, out count, nodes.Length);
        if (Length(out int count) != 4 || count != 1 || nodes[0].Point != path._pathCorners[2]
            || nodes[0].From != 2 || nodes[1] != default || nodes[^1] != default)
            throw new Exception("Stale tail affected the length, final vision node or following slot");
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i=0; i<10000; i++) Length(out _);
        if (GC.GetAllocatedBytesForCurrentThread()!=before) throw new Exception("Allocated while re-reading the path");
        foreach (int reported in new[]{ 0, -1, 200 })
        {
            path.PathToEnemy.Reported = reported;
            path.CacheCorners();
            if (path.PathCornerCount != Math.Clamp(reported, 0, path._pathCorners.Length))
                throw new Exception("Invalid logical count");
        }
        path.PathToEnemy.Reported=64;
        path.CacheCorners();
        if (path.PathCornerCount!=64 || path._pathCorners.Length!=128) throw new Exception("Truncated buffer");
        return 6;
    }
}
