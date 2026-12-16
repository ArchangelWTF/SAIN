using System.Numerics;

namespace SAIN.Classes.Bot.Search;

// Track returns to a small area on an unchanged, distant contact. Count
// excursions, not frames. A route to a new area starts its own window.
internal struct CoverCircuit
{
    private bool _started;
    private bool _away;
    private Vector3 _origin;
    private Vector3 _known;
    private float _stamp;
    private float _since;
    private float _last;
    private int _returns;

    internal bool Repeating(float now, float evidence, Vector3 position, Vector3 destination)
    {
        float offset = Vector3.DistanceSquared(position, _origin);
        if (
            !_started
            || _stamp != evidence
            || _known != destination
            || now < _last
            || now - _last > 2f
            || now - _since > 120f
            || offset > 40f * 40f
        )
        {
            this = new CoverCircuit
            {
                _started = true,
                _stamp = evidence,
                _origin = position,
                _known = destination,
                _since = now,
                _last = now,
            };
            return false;
        }

        _last = now;
        if (offset >= 8f * 8f)
        {
            _away = true;
        }

        if (offset > 4f * 4f)
        {
            return false;
        }

        if (_away)
        {
            _returns++;
            _away = false;
        }

        return _returns >= 2 && now - _since >= 45f && now - _stamp >= 90f;
    }
}

// COMET P09: measure uninterrupted idleness against the same actual piece of evidence.
internal struct TacticalContactWatch
{
    private bool _observing;
    private object _subject;
    private float _lastTick;
    private float _started;
    private float _stamp;
    private Vector3 _origin;
    private Vector3 _destination;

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
            !_observing
            || !ReferenceEquals(target, _subject)
            || _stamp != evidenceStamp
            || now < _lastTick
            || now - _lastTick > 2f
            || Vector3.DistanceSquared(_origin, position) >= movementThreshold * movementThreshold
            || _destination != knownPoint
        )
        {
            _observing = true;
            _subject = target;
            _started = now;
            _stamp = evidenceStamp;
            _origin = position;
            _destination = knownPoint;
        }

        _lastTick = now;
        return now - _started;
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
