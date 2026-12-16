using Vector3 = System.Numerics.Vector3;

internal partial class ReturnProbe
{
    private const float OFF_NAVMESH_GRACE_TIME = 0.5f;
    private const float OFF_NAVMESH_DIRECT_TIME = 1.75f;
    private const float OFF_NAVMESH_GIVE_UP_TIME = 3f;
    private const float OFF_NAVMESH_MIN_PROGRESS = 0.2f;

    private float _offNavMeshSince = -1f;
    private float _returnStartDistance = -1f;
    private bool _returnToLastSpot;
    private readonly BotDouble Bot = new();

    internal static void Verify(Action<bool, string> require)
    {
        var probe = new ReturnProbe();
        var nav = probe.Bot.Transform.NavData;
        var feet = probe.Bot.PlayerComponent.CharacterController;
        nav.Position = new(1, 1, 0);
        nav.LastOnNavMeshPosition = new(-2, 0, 0);
        nav.TimeLastOnNavMesh = 9;
        Time.time = 10;
        require(!probe.ReturnToNavMesh(), "a bot on the navmesh follows its path");
        nav.IsOnNavMesh = false;
        require(!probe.ReturnToNavMesh(), "a short step off the navmesh is left alone");
        Time.time = 10.6f;
        require(probe.ReturnToNavMesh() && feet.Target == nav.Position, "then the bot walks to the closest navmesh");
        Time.time = 12;
        require(probe.ReturnToNavMesh() && feet.Target == nav.LastOnNavMeshPosition, "a blocked bot tries the spot it came from");
        Time.time = 13.1f;
        require(!probe.ReturnToNavMesh(), "the bot's action gets a turn");
        Time.time = 13.2f;
        require(!probe.ReturnToNavMesh(), "and the walk back starts over");
        Time.time = 13.8f;
        require(probe.ReturnToNavMesh() && feet.Target == nav.Position, "with the closest navmesh first");
        probe.Bot.Position = new(.5f, 0, 0);
        Time.time = 15.1f;
        require(probe.ReturnToNavMesh() && feet.Target == nav.Position, "a bot that gets closer keeps going");
        nav.IsOnNavMesh = true;
        require(!probe.ReturnToNavMesh(), "back on the navmesh the path takes over");
    }

    private static class Time { public static float time; }

    private sealed class BotDouble
    {
        public Vector3 Position;
        public readonly TransformDouble Transform = new();
        public readonly PlayerDouble PlayerComponent = new();
    }

    private sealed class TransformDouble { public readonly NavDouble NavData = new(); }

    private sealed class NavDouble
    {
        public bool IsOnNavMesh = true;
        public float TimeLastOnNavMesh;
        public Vector3 Position;
        public Vector3 LastOnNavMeshPosition;
    }

    private sealed class PlayerDouble { public readonly FeetDouble CharacterController = new(); }

    private sealed class FeetDouble
    {
        public Vector3 Target;

        public void SetTargetMoveDirection(Vector3 direction, Vector3 target, PlayerDouble player, float slow, float stop)
        {
            Target = target;
        }
    }
}
