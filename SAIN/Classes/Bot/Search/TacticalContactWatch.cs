using System.Numerics;

namespace SAIN.Classes.Bot.Search;

// Track returns to a small area on an unchanged, distant contact. Count
// excursions, not frames. A route to a new area starts its own window.
internal struct CoverCircuit
{
    private bool started;
    private bool away;
    private Vector3 origin;
    private Vector3 known;
    private float stamp;
    private float since;
    private float last;
    private int returns;

    internal bool Repeating(float now, float evidence, Vector3 position, Vector3 destination)
    {
        float offset = Vector3.DistanceSquared(position, origin);
        if (
            !started
            || stamp != evidence
            || known != destination
            || now < last
            || now - last > 2f
            || now - since > 120f
            || offset > 40f * 40f
        )
        {
            this = new CoverCircuit
            {
                started = true,
                stamp = evidence,
                origin = position,
                known = destination,
                since = now,
                last = now,
            };
            return false;
        }
        last = now;
        if (offset >= 8f * 8f)
        {
            away = true;
        }
        if (offset > 4f * 4f)
        {
            return false;
        }
        if (away)
        {
            returns++;
            away = false;
        }
        return returns >= 2 && now - since >= 45f && now - stamp >= 90f;
    }
}

// COMET P09: measure uninterrupted idleness against the same actual piece of evidence.
internal struct TacticalContactWatch
{
    private bool observing;
    private object subject;
    private float lastTick;
    private float started;
    private float stamp;
    private Vector3 origin;
    private Vector3 destination;

    internal void Clear()
    {
        this = default;
    }

    internal float Observe(
        object target,
        float now,
        float evidenceStamp,
        Vector3 position,
        Vector3 knownPoint,
        float movementThreshold,
        bool idle
    )
    {
        if (!idle)
        {
            Clear();
            return 0f;
        }
        if (
            !observing
            || !ReferenceEquals(target, subject)
            || stamp != evidenceStamp
            || now < lastTick
            || now - lastTick > 2f
            || Vector3.DistanceSquared(origin, position) >= movementThreshold * movementThreshold
            || destination != knownPoint
        )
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

    internal static bool DistantHold(float distance, float silence, float stationary)
    {
        return distance >= 150f && silence >= 40f && stationary >= 25f;
    }

    internal static string ScavRelease(bool searching, bool seen, float range, float silence, float stationary)
    {
        if (!float.IsFinite(range) || !float.IsFinite(silence) || range < 0f)
        {
            return null;
        }
        if (searching && range >= 15f && silence >= 30f && stationary >= 20f)
        {
            return "scav-search-no-progress";
        }
        // Preserve close ambushes. An unconfirmed sound does not justify the
        // same radius as a contact the bot actually saw.
        if (!searching && range >= (seen ? 40f : 25f) && range < 150f && silence >= 40f && stationary >= 30f)
        {
            return "scav-cover-no-progress";
        }
        return !searching && DistantHold(range, silence, stationary) ? "distant-stale-scav-cover" : null;
    }

    internal static string ForgetReason(bool visible, bool visited, float silence, float requiredSilence, float unstarted)
    {
        if (visible || silence < requiredSilence)
        {
            return null;
        }
        if (visited)
        {
            return "search-check-position-empty";
        }
        return unstarted >= 45f ? "search-stalled-before-first-move" : null;
    }
}
