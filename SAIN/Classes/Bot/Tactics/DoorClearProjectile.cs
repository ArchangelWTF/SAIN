namespace SAIN.SAINComponent.Classes.Tactics;

// The request starts the hand animation. The projectile clock starts on the game event.
internal sealed class DoorClearProjectile(string owner, string item, float now, float fuse)
{
    internal int? Id { get; private set; }

    private float? _explodedAt;
    private float _deadline = now + 8f;

    internal bool Thrown(string thrower, string sourceItem, int id, float at)
    {
        if (Id.HasValue || thrower != owner || sourceItem != item || !float.IsFinite(at))
        {
            return false;
        }

        Id = id;
        _deadline = at + System.Math.Max(8f, fuse + 1f);
        return true;
    }

    internal bool Exploded(string thrower, int id, float at)
    {
        if (_explodedAt.HasValue || thrower != owner || Id != id || !float.IsFinite(at))
        {
            return false;
        }

        _explodedAt = at;
        return true;
    }

    internal bool Ready(float at)
    {
        return _explodedAt is float observed && at >= observed + .3f;
    }

    internal bool TimedOut(float at)
    {
        return !_explodedAt.HasValue && at >= _deadline;
    }
}
