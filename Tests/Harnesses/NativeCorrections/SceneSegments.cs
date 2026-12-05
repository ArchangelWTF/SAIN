using System.Numerics;

internal static partial class SceneSegments
{
    internal static readonly List<(Vector3 Start,Vector3 Delta)> Queries = new();
    internal static int BlockedCall;
    private static Vector3 CalculateForce(Vector3 start,Vector3 delta) => start + delta;
    private static bool TrySegment(Vector3 start,Vector3 delta,out Vector3 hit)
    {
        Queries.Add((start,delta));
        hit=start+delta*.5f;
        return Queries.Count==BlockedCall;
    }

    internal static (float Original,float Forward) Sample(int blocked)
    {
        Queries.Clear();
        BlockedCall=blocked;
        var original=DangerPoints(Vector3.Zero,Vector3.UnitX*12,1,out var corrected);
        return (original.X,corrected.X);
    }
}
