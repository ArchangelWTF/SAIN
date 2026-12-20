using UnityEngine;
using UnityEngine.AI;
using SAIN.SAINComponent.SubComponents.CoverFinder;

internal static class CoverPathChecks
{
    public static void Run()
    {
        var buffer = new Vector3[32];
        var path = new PathData();
        foreach (int length in new[] { 0, 1, 2, 31, 32, 33, 75, 4 })
        {
            NavMesh.Route = Enumerable.Range(0, length).Select(i => new Vector3(i, i%3, i%7)).ToArray();
            NavMeshPath.Reads = 0;
            int count = path.CalcPath(default, default, buffer, out var corners);
            float expected = 0;
            for (int i = 1; i < length; ++i)
                expected += (NavMesh.Route[i-1] - NavMesh.Route[i]).magnitude;
            if (count != length || !corners.Take(count).SequenceEqual(NavMesh.Route)
                || path.PathLength != expected || path.RoundedPathLength != (int)expected
                || NavMeshPath.Reads != (length is >= 2 and < 32 ? 0 : 1))
                throw new Exception($"Incorrect cover path for {length} corners");
            path.CalcPath(default, default);
            if (path.PathLength != expected) throw new Exception("Relocation distance changed");
        }
        NavMesh.Partial = true;
        if (path.CalcPath(default, default, buffer, out var failed) != 0 || failed != null || path.PathLength != float.MaxValue)
            throw new Exception("Partial path returned stale corners");
        NavMesh.Partial = false;
        Console.WriteLine("Passed complete, partial, short and overflowing cover routes.");
    }
}

namespace UnityEngine
{
    public static class Mathf { public static int FloorToInt(float f) => (int)MathF.Floor(f); }
}

namespace UnityEngine.AI
{
    public enum NavMeshPathStatus { PathComplete, PathPartial }
    public class NavMeshPath
    {
        public NavMeshPathStatus status;
        public static int Reads;
        public Vector3[] corners { get { Reads++; return NavMesh.Route.ToArray(); } }
        public int GetCornersNonAlloc(Vector3[] buffer)
        {
            int count = Math.Min(buffer.Length, NavMesh.Route.Length);
            Array.Copy(NavMesh.Route, buffer, count);
            return count;
        }
        public void ClearCorners() { }
    }
    public static class NavMesh
    {
        public const int AllAreas = -1;
        public static bool Partial;
        public static Vector3[] Route;
        public static void CalculatePath(Vector3 source, Vector3 target, int mask, NavMeshPath path) =>
            path.status = Partial ? NavMeshPathStatus.PathPartial : NavMeshPathStatus.PathComplete;
    }
}
