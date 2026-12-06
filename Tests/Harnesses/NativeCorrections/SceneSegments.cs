using System.Numerics;

internal static partial class SceneSegments
{
    internal static readonly List<(Vector3 Start,Vector3 Delta)> Queries = new();
    internal static int BlockedCall;
    private static Action DuringQuery;
    internal static void VerifyNested(Action<bool,string> check)
    {
        Queries.Clear(); BlockedCall=0;
        DuringQuery=()=>{
            DuringQuery=null;
            try
            {
                _=DangerPoints(Vector3.UnitX*90,Vector3.UnitX*6,1,out var nested);
                check(nested.X==96,"nested prediction has own target");
                throw new InvalidOperationException("observer failed");
            }
            catch(InvalidOperationException failure) when(failure.Message=="observer failed") {}
        };
        var original=DangerPoints(Vector3.Zero,Vector3.UnitX*12,1,out var outer);
        check(original.X==12 && outer.X==12,"outer prediction survives nested callback and exception");
    }
    private static Vector3 CalculateForce(Vector3 start,Vector3 delta) => start + delta;
    private static bool TrySegment(Vector3 start,Vector3 delta,out Vector3 hit)
    {
        Queries.Add((start,delta));
        DuringQuery?.Invoke();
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
