using System;

namespace SAIN.SAINComponent.Classes.Tactics.Contact;

internal enum AvoidanceAction
{
    None,
    LetPass,
    BreakContact,
}

// One personal roll for a contact, including declined rolls. Switching targets or
// briefly losing line of sight must not turn a probability into a certainty.
internal sealed class ConflictEncounter
{
    private float _lastDecision = float.NegativeInfinity;
    private float _until;

    internal AvoidanceAction Action { get; private set; }

    internal string Reason { get; set; }

    internal bool FirstDecision(float now)
    {
        bool fresh = now - _lastDecision > 60;
        _lastDecision = now;
        if (fresh)
        {
            Stop();
        }

        return fresh;
    }

    internal static double Chance(string personality, bool valuable, bool leaving, bool injured, bool scav, double scale)
    {
        bool cautious = personality is "Rat" or "Coward";
        if (!valuable && !leaving && !injured && !(cautious && scav))
        {
            return 0;
        }

        double chance = personality switch
        {
            "Coward" => .40,
            "Rat" => .32,
            "Timmy" or "SnappingTurtle" => .18,
            "Chad" or "GigaChad" or "Wreckless" => .04,
            _ => .12,
        };
        if (valuable)
        {
            chance += .20;
        }

        if (leaving)
        {
            chance += .25;
        }

        if (injured)
        {
            chance += .12;
        }

        return Math.Min(.90, chance * scale);
    }

    internal void Start(float now, double chance, double roll, bool looking, bool wantsCover, bool canWithdraw)
    {
        if (roll >= chance)
        {
            return;
        }

        if (canWithdraw && (looking || wantsCover))
        {
            Action = AvoidanceAction.BreakContact;
        }
        else if (!looking)
        {
            Action = AvoidanceAction.LetPass;
        }

        _until = now + 12;
    }

    internal bool Continue(float now, bool danger, bool looking, bool canWithdraw)
    {
        if (
            now >= _until
            || danger
            || Action == AvoidanceAction.LetPass && looking
            || Action == AvoidanceAction.BreakContact && !canWithdraw
        )
        {
            Stop();
        }

        return Action != AvoidanceAction.None;
    }

    internal bool CanLeaveContact(bool visible, float sinceSeen, float sinceLastEvidence)
    {
        return Action != AvoidanceAction.None && !visible && sinceSeen >= 1.5f && sinceLastEvidence >= 1.5f;
    }

    internal void Stop()
    {
        Action = AvoidanceAction.None;
    }
}

// Do not perpetually renew a distant contact with copies of the same squad ping.
// A changed location, approaching the contact or a new encounter earns a new report.
internal struct RemoteReport
{
    private bool _active;
    private float _last;
    private float _x;
    private float _y;
    private float _z;

    internal bool Duplicate(float now, float rangeSquared, float px, float py, float pz, bool threatened)
    {
        if (rangeSquared <= 75 * 75 || threatened)
        {
            this = default;
            return false;
        }

        float dx = px - _x;
        float dy = py - _y;
        float dz = pz - _z;
        bool repeat = _active && now >= _last && now - _last < 45f && dx * dx + dz * dz < 15 * 15 && Math.Abs(dy) < 3f;
        _last = now;
        if (!repeat)
        {
            _active = true;
            _x = px;
            _y = py;
            _z = pz;
        }

        return repeat;
    }
}

internal static class ContactHandoff
{
    // A report across the map does not put an isolated squadmate in combat.
    internal static bool LocalReport(float toSenderSquared, float toContactSquared)
    {
        return toSenderSquared <= 75 * 75 || toContactSquared <= 50 * 50;
    }

    internal static bool RemoteReportExpired(float distance, float age, float personalQuiet)
    {
        return distance > 75f && age >= 8f && personalQuiet >= 12f;
    }

    internal static bool Safe(bool retreat, float quiet, bool exposed, float startRange, float currentRange)
    {
        return !exposed && quiet >= (retreat ? 3f : 1.5f) && (!retreat || currentRange >= Math.Max(12f, startRange + 8f));
    }
}
