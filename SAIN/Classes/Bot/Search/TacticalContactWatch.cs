using System.Numerics;

namespace SAIN.Classes.Bot.Search;

// COMET P09: measure uninterrupted idleness against the same actual piece of evidence.
internal struct TacticalContactWatch
{
    private bool observing;
    private object subject;
    private float lastTick, started, stamp;
    private Vector3 origin, destination;

    internal void Clear() => this = default;

    internal float Observe(object target, float now, float evidenceStamp, Vector3 position, Vector3 knownPoint, float movementThreshold, bool idle)
    {
        if (!idle) { Clear(); return 0f; }
        if (!observing || !ReferenceEquals(target, subject) || stamp != evidenceStamp ||
            now < lastTick || now - lastTick > 2f || Vector3.DistanceSquared(origin, position) >= movementThreshold * movementThreshold ||
            destination != knownPoint)
        {
            observing = true;
            subject = target;
            started = now;
            stamp = evidenceStamp;
            origin = position;
            destination = knownPoint;
        }
        lastTick = now;
        return now - started;
    }

    internal static bool DistantHold(float distance, float silence, float stationary) =>
        distance >= 150f && silence >= 90f && stationary >= 45f;

    internal static string ForgetReason(bool visible, bool visited, float silence, float requiredSilence, float unstarted)
    {
        if (visible || silence < requiredSilence) return null;
        if (visited) return "search-check-position-empty";
        return unstarted >= 45f ? "search-stalled-before-first-move" : null;
    }
}
