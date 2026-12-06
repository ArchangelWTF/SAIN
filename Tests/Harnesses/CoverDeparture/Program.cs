var mover = new Mover();
var nav = mover.Bot.Transform.NavData;
var candidate = new CoverPoint { Position = 17 };
int checks = 0;
void Check(bool valid, string name)
{
    if (!valid) throw new Exception(name);
    checks++;
}
void Reject(CoverPoint point, string name)
{
    int before = mover.Starts;
    Check(!mover.GoToCoverPoint(point, false) && mover.Starts == before, name);
}
Reject(null, "No destination");
candidate.Collider = null;
Reject(candidate, "Collider disappeared between publication and departure");
candidate.Collider = new();
candidate.CoverData.IsBad = true;
Reject(candidate, "Published cover later marked bad");
candidate.CoverData.IsBad = false;
candidate.Spotted = true;
Reject(candidate, "Published cover exposed");
candidate.Spotted = false;
SeasonalCover.Usable=false;
Reject(candidate,"A cached point became bare foliage before departure");
SeasonalCover.Usable=true;
mover.Bot.Cover.Rejected=candidate;
Reject(candidate,"An exposed point is still on the active escape list");
mover.Bot.Cover.Rejected=null;
nav.IsOnNavMesh = false;
Reject(candidate, "Bot off the NavMesh");
nav.IsOnNavMesh = true;
candidate.PathData.Path.status = NavMeshPathStatus.PathPartial;
Reject(candidate, "Partial path");
candidate.PathData.Path.status = NavMeshPathStatus.PathComplete;
candidate.PathData.TimeSinceLastUpdated = 1;
NavMesh.Result = NavMeshPathStatus.PathInvalid;
Reject(candidate, "Outdated complete path recalculated to invalid");
Check(NavMesh.Calls == 1 && NavMesh.Origin == nav.Position && NavMesh.Destination == candidate.Position
    && candidate.PathData.Path.Clears == 1, "Revalidation starts at the current position and checks the published destination");
NavMesh.Result = NavMeshPathStatus.PathComplete;
Check(mover.GoToCoverPoint(candidate, false) && mover.Walks == 1 && mover.LastPath == candidate.PathData.Path,
    "Walk receives the newly completed path");
candidate.PathData.TimeSinceLastUpdated = .5f;
Check(mover.GoToCoverPoint(candidate, true, ESprintUrgency.High) && mover.Runs == 1 && mover.Urgency == ESprintUrgency.High
    && NavMesh.Calls == 2, "Fresh complete path goes straight to the sprint controller at the caller's urgency");
mover.Accept = false;
Check(!mover.GoToCoverPoint(candidate, false) && mover.Walks == 2, "Movement refusal is propagated");
mover.Accept = true;
mover.Bot.Cover.CoverFinder.UsesCompletedResults = false;
// This bot uses the native finder and is outside the exposure feature's role scope.
mover.Bot.Cover.ExposureActive = false;
candidate.Spotted = true;
Check(mover.GoToCoverPoint(candidate, false), "Unscoped bots preserve the native departure path");
var owned = mover._preparedPath1.NavMeshPath;
var replacement = mover._preparedPath2.NavMeshPath;
mover.CancelTacticalRoute(owned);
Check(mover._preparedPath1.Cancels == 1 && mover._preparedPath2.Cancels == 0, "Cancel only the original route");
mover._preparedPath1.NavMeshPath = replacement;
mover.CancelTacticalRoute(owned);
mover.CancelTacticalRoute(null);
Check(mover._preparedPath1.Cancels == 1 && mover._preparedPath2.Cancels == 0, "A late release leaves replacement routes intact");
Console.WriteLine($"{checks} cover departure checks passed against the native mover.");

internal enum ESprintUrgency { Low, High }
internal enum NavMeshPathStatus { PathInvalid, PathPartial, PathComplete }
internal class PointInfo { public bool IsBad; }
internal class Path
{
    public NavMeshPathStatus status;
    public int Clears;
    public void ClearCorners() => Clears++;
}
internal class PathData { public float TimeSinceLastUpdated; public Path Path = new(); }
internal class CoverPoint
{
    public object Collider = new();
    public PointInfo CoverData = new();
    public PathData PathData = new();
    public bool Spotted;
    public int Position;
}
internal class PlayerNavData { public bool IsOnNavMesh = true; public int Position = 5; }
internal class Transform { public PlayerNavData NavData = new(); }
internal class Finder { public bool UsesCompletedResults = true; }
internal partial class Cover
{
    public Finder CoverFinder = new();
    public CoverPoint Rejected;
    internal bool ExposureActive = true;
    internal object Bot => this;
    internal Cover CurrentEscape(object bot) => this;
    internal bool Rejects(CoverPoint point) => ReferenceEquals(point,Rejected);
}
internal static class SeasonalCover
{
    internal static bool Usable=true;
    internal static bool SeasonalCoverUsable(object bot,CoverPoint point) => Usable;
}
internal class Bot { public Transform Transform = new(); public Cover Cover = new(); }
internal static class NavMesh
{
    public static int Calls, Origin, Destination;
    public static NavMeshPathStatus Result;
    public static void CalculatePath(int origin, int target, int mask, Path output)
    {
        Calls++;
        Origin = origin;
        Destination = target;
        output.status = Result;
    }
}
internal partial class Mover
{
    internal readonly PreparedPath _preparedPath1 = new(), _preparedPath2 = new();
    internal int PathOrigin(int position) => position;
    public Bot Bot = new();
    public int Walks, Runs;
    public int Starts => Walks + Runs;
    public bool Accept = true;
    public Path LastPath;
    public ESprintUrgency Urgency;
    private bool WalkToPointByWay(Path path)
    {
        Walks++;
        LastPath = path;
        return Accept;
    }
    private bool RunToPointByWay(Path path, bool stop, int reach, ESprintUrgency urgency)
    {
        Runs++;
        LastPath = path;
        Urgency = urgency;
        return Accept;
    }
}
internal class NavMeshPath { }
internal class PreparedPath {
    internal NavMeshPath NavMeshPath = new();
    internal int Cancels;
    internal void Cancel() => Cancels++;
}
