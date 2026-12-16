using System;
using System.Collections.Generic;

namespace SAIN.SAINComponent.Classes.Tactics.Contact;

public sealed class OutdoorRelocationConfig
{
    public bool Enabled { get; set; } = true;
    public bool Grenade { get; set; } = true;
    public double Chance { get; set; } = 70;
    public double SightLoss { get; set; } = 1.5;
    public double MinDistance { get; set; } = 5;
    public double MaxDistance { get; set; } = 17;
    public double MaxPath { get; set; } = 26;
    public double PreferredAngle { get; set; } = 25;
    public double MoveTimeout { get; set; } = 12;
    public double SessionTimeout { get; set; } = 30;
    public double RetryDelay { get; set; } = 20;

    public void Validate()
    {
        TacticValue.Range(Chance, 0, 100, nameof(Chance));
        TacticValue.Range(SightLoss, .5, 5, nameof(SightLoss));
        TacticValue.Range(MinDistance, 3, 15, nameof(MinDistance));
        TacticValue.Range(MaxDistance, 5, 25, nameof(MaxDistance));
        TacticValue.Range(MaxPath, 5, 40, nameof(MaxPath));
        TacticValue.Range(PreferredAngle, 5, 60, nameof(PreferredAngle));
        TacticValue.Range(MoveTimeout, 3, 20, nameof(MoveTimeout));
        TacticValue.Range(SessionTimeout, 10, 45, nameof(SessionTimeout));
        TacticValue.Range(RetryDelay, 10, 90, nameof(RetryDelay));
        if (MaxDistance < MinDistance || MaxPath < MaxDistance || SessionTimeout < MoveTimeout)
        {
            throw new ArgumentException("Relocation distance and time limits must be ordered.");
        }
    }
}

// First contact and the single relocation roll belong to this bot/enemy pair for the raid.
public sealed class RelocationHistory
{
    private readonly Dictionary<string, bool> _canRoll = new(StringComparer.Ordinal);

    public int Count
    {
        get { return _canRoll.Count; }
    }

    public void Observe(string id, bool incoming, bool seen, double seenAge)
    {
        if (id.Length == 0 || (!incoming && !seen) || _canRoll.ContainsKey(id))
        {
            return;
        }
        _canRoll.Add(id, incoming && !(seen && seenAge > .5));
    }

    public bool Eligible(string id)
    {
        return _canRoll.TryGetValue(id, out bool eligible) && eligible;
    }

    public void Attempt(string id)
    {
        _canRoll[id] = false;
    }

    public void Clear()
    {
        _canRoll.Clear();
    }
}

public enum RelocationRoute
{
    AwaitingPath,
    ToSelectedCover,
    Replaced,
}

public sealed class RelocationFrame
{
    public RelocationRoute Route;
    public double Now;
    public double ContactAge;
    public double SightAge;
    public double Distance;
    public double Speed;
    public string Target = "";
    public string Key = "";
    public string Source = "";
    public string Block = "";
    public ContactPoint Position;
    public ContactPoint Known;
    public bool Outdoor;
    public bool InCover;
    public bool Visible;
    public bool Hurt;
    public bool LongWeapon;
    public bool HealthyPusher;
    public bool MatesEngaging;
    public bool OtherTactic;
    public bool NativeMoveStarted;
    public bool HandsReady;
}

public sealed class RelocationCandidate
{
    public string Id = "";
    public string Refusal = "";
    public ContactPoint Position;
    public double Distance;
    public double PathLength;
    public double Angle;
    public double Exposure;
    public int Protection;
    public int OriginalProtection;
    public bool Safe;

    public double Score(OutdoorRelocationConfig c)
    {
        return -Distance;
    }
}

public sealed class RelocationTrace
{
    public string State = "planning";
    public string Reason = "";
    public string Target = "";
    public string Source = "";
    public string Destination = "";
    public string GrenadeOutcome = "not-tried";
    public string Action = "Freeze";
    public int Episode;
    public int MoveOrders;
    public int OrdersAwaitingPath;
    public int Samples;
    public int ConcealedPoints;
    public int Candidates;
    public int Rejected;
    public int Protection;
    public int OriginalProtection;
    public double ValidFor;
    public double Chance;
    public double Roll = -1;
    public double Elapsed;
    public double HoldSeconds;
    public double HoldElapsed;
    public double SharedCooldownUntil;
    public double ContactAge;
    public double SightAge;
    public double PathLength;
    public double Angle;
    public double Exposure;
    public double Score;
    public double Speed;
    public double DistanceMoved;
    public double X;
    public double Y;
    public double Z;
    public double KnownX;
    public double KnownY;
    public double KnownZ;
    public double DestinationX;
    public double DestinationY;
    public double DestinationZ;
    public bool Requested;
    public bool Accepted;
    public bool MoveRequested;
    public bool NativePathReused;
    public bool MovementObserved;
    public bool Arrived;
    public bool HoldApplied;
    public bool ThrowAccepted;
    public bool ProjectileObserved;
    public string[] Alternatives = Array.Empty<string>();
}

public sealed class OutdoorRelocation
{
    private readonly RepositionCooldown _cooldown;

    public OutdoorRelocation()
        : this(new RepositionCooldown()) { }

    public OutdoorRelocation(RepositionCooldown cooldown)
    {
        _cooldown = cooldown;
    }

    public readonly RelocationHistory History = new();
    public RelocationTrace? Trace { get; private set; }
    public bool DescribeAlternatives { get; set; } = true;

    public bool Holding
    {
        get { return Trace?.State == "holding"; }
    }

    public bool Active
    {
        get { return Trace?.State is "planning" or "ready" or "throwing" or "moving" or "holding"; }
    }

    public ContactPoint Origin;
    public ContactPoint Known;
    public ContactPoint Goal;
    private double _started;
    private double _movingAt;
    private double _holdAt;
    private double _progressAt;
    private double _bestRemaining;
    private double _lastTime;
    private double _throwAt;
    private double _releaseAt = -1;
    private double _nextMoveOrder;
    private Func<double>? _holdRoll;
    private int _episode;

    public static bool Valid(double v)
    {
        return TacticValue.Finite(v) && v >= 0;
    }

    public static string Gate(RelocationFrame f, OutdoorRelocationConfig c, bool active = false)
    {
        if (!c.Enabled)
        {
            return "relocate-disabled";
        }
        if (f.Block.Length > 0)
        {
            return f.Block;
        }
        if (!Valid(f.Now) || !Valid(f.ContactAge) || !Valid(f.SightAge) || !f.Position.Finite || !f.Known.Finite || !Valid(f.Speed))
        {
            return "relocate-invalid-context";
        }
        if (f.Target.Length == 0 || !active && (f.Source.Length == 0 || f.ContactAge > 30))
        {
            return "relocate-no-fresh-known-contact";
        }
        if (!active && f.OtherTactic)
        {
            return "relocate-other-tactic";
        }
        if (!active && !f.Outdoor)
        {
            return "relocate-outdoor-context-required";
        }
        if (f.Visible && !(active && f.Distance > 20))
        {
            return "relocate-visible-threat";
        }
        if (!active && (!f.InCover || f.SightAge < c.SightLoss))
        {
            return "relocate-wait-for-cover-and-quiet";
        }
        return "";
    }

    public static double Chance(RelocationFrame f, OutdoorRelocationConfig c)
    {
        return Math.Min(
            100,
            c.Chance * (f.Hurt ? 1.3 : 1) * (f.LongWeapon ? 1.3 : 1) * (f.HealthyPusher ? .8 : 1) * (f.MatesEngaging ? .7 : 1)
        );
    }

    public bool Begin(RelocationFrame f, OutdoorRelocationConfig c, Func<double> random)
    {
        if (Active || f.Now < _cooldown.Until || Gate(f, c).Length > 0 || !History.Eligible(f.Key.Length > 0 ? f.Key : f.Target))
        {
            return false;
        }
        var roll = random();
        if (!Valid(roll) || roll >= 1)
        {
            return false;
        }
        History.Attempt(f.Key.Length > 0 ? f.Key : f.Target);
        Origin = f.Position;
        Known = f.Known;
        Goal = Origin;
        _started = _lastTime = f.Now;
        _releaseAt = -1;
        Trace = new()
        {
            Episode = ++_episode,
            Target = f.Target,
            Source = f.Source,
            Chance = Chance(f, c),
            Roll = roll * 100,
            ContactAge = f.ContactAge,
            SightAge = f.SightAge,
            X = Origin.X,
            Y = Origin.Y,
            Z = Origin.Z,
            KnownX = Known.X,
            KnownY = Known.Y,
            KnownZ = Known.Z,
            Requested = true,
        };
        if (Trace.Roll >= Trace.Chance)
        {
            End("relocate-chose-to-stay");
            return false;
        }
        Trace.Reason = "relocate-searching-better-cover";
        _holdRoll = random;
        Trace.ValidFor = .3;
        return true;
    }

    public static string Reject(RelocationCandidate v, OutdoorRelocationConfig c)
    {
        if (!v.Safe || v.Refusal.Length > 0)
        {
            return v.Refusal.Length > 0 ? v.Refusal : "relocate-unsafe-candidate";
        }
        if (
            !v.Position.Finite
            || !Valid(v.Distance)
            || !Valid(v.PathLength)
            || !Valid(v.Angle)
            || !Valid(v.Exposure)
            || v.Angle > 180
            || v.Exposure > 1
            || v.Protection < 0
            || v.Protection > 3
            || v.OriginalProtection < 0
            || v.OriginalProtection > 3
        )
        {
            return "relocate-invalid-candidate";
        }
        // Radius limits apply to the search rings. NavMesh projection can shift a valid point.
        if (v.PathLength > c.MaxPath)
        {
            return "relocate-route-too-long-or-close";
        }
        if (v.Angle < c.PreferredAngle)
        {
            return "relocate-bearing-too-small";
        }
        return "";
    }

    public void Candidate(RelocationCandidate v, OutdoorRelocationConfig c)
    {
        if (!Active)
        {
            return;
        }
        var t = Trace!;
        t.Candidates++;
        string why = Reject(v, c);
        if (why.Length > 0)
        {
            t.Rejected++;
        }
        if (!DescribeAlternatives)
        {
            return;
        }
        var list = new List<string>(t.Alternatives);
        if (list.Count >= 8)
        {
            list.RemoveAt(0);
        }
        list.Add(
            v.Id
                + ": "
                + (
                    why.Length > 0
                        ? why
                        : "safe alternative; score " + v.Score(c).ToString("F2", System.Globalization.CultureInfo.InvariantCulture)
                )
        );
        t.Alternatives = list.ToArray();
    }

    public bool Select(RelocationCandidate v, OutdoorRelocationConfig c)
    {
        if (Trace?.State != "planning" || Reject(v, c).Length > 0)
        {
            return false;
        }
        Goal = v.Position;
        var t = Trace;
        t.State = "ready";
        t.HoldSeconds = 5 + 5 * _holdRoll!();
        _holdRoll = null;
        t.Reason = "relocate-better-cover-selected";
        t.Destination = v.Id;
        t.DestinationX = Goal.X;
        t.DestinationY = Goal.Y;
        t.DestinationZ = Goal.Z;
        t.Protection = v.Protection;
        t.OriginalProtection = v.OriginalProtection;
        t.PathLength = v.PathLength;
        t.Angle = v.Angle;
        t.Exposure = v.Exposure;
        t.Score = v.Score(c);
        return true;
    }

    public void NativeAccepted(bool accepted)
    {
        if (Active)
        {
            Trace!.Accepted = accepted;
        }
    }

    public void Throw(bool accepted, double now, string outcome)
    {
        if (Trace?.State != "ready")
        {
            return;
        }
        Trace.ThrowAccepted = accepted;
        Trace.GrenadeOutcome = outcome;
        if (accepted)
        {
            Trace.State = "throwing";
            Trace.Action = "ThrowGrenade";
            _throwAt = now;
            Trace.Reason = "relocate-wait-for-projectile-and-hands";
        }
    }

    public void Projectile(double now)
    {
        if (Trace?.State == "throwing" && now >= _throwAt)
        {
            Trace.ProjectileObserved = true;
            _releaseAt = now;
            Trace.GrenadeOutcome = "release-observed";
        }
    }

    public bool CanMove(RelocationFrame f)
    {
        return Trace?.State == "ready"
            || Trace?.State == "throwing" && (Trace.ProjectileObserved ? f.Now - _releaseAt >= .2 : f.Now - _throwAt > 4);
    }

    private ContactPoint _moveOrigin;

    private bool SameMoveDestination(ContactPoint point)
    {
        var delta = point - Goal;
        // Same 3D tolerance as the native mover's TryUpdatePath.
        return delta.Dot(delta) < .5;
    }

    public RelocationRoute ClassifyRoute(ContactPoint? cover, ContactPoint? active, ContactPoint? queued, bool activeComplete)
    {
        // SAIN can leave the outgoing path active until it starts its queued replacement.
        var next = queued ?? active;
        if ((cover.HasValue && !SameMoveDestination(cover.Value)) || (next.HasValue && !SameMoveDestination(next.Value)))
        {
            return RelocationRoute.Replaced;
        }
        return active.HasValue && activeComplete && SameMoveDestination(active.Value)
            ? RelocationRoute.ToSelectedCover
            : RelocationRoute.AwaitingPath;
    }

    public bool TryBeginMoveOrder(double now, RelocationRoute route)
    {
        if (Trace?.State != "moving" || route == RelocationRoute.Replaced || now < _nextMoveOrder)
        {
            return false;
        }
        if (Trace.MoveOrders > 0 && route == RelocationRoute.AwaitingPath)
        {
            Trace.OrdersAwaitingPath++;
        }
        Trace.MoveOrders++;
        _nextMoveOrder = now + .6;
        return true;
    }

    public bool AtDestination(ContactPoint position)
    {
        var offset = position - Goal;
        return offset.X * offset.X + offset.Z * offset.Z < .7 * .7;
    }

    public void MoveRequested(double now, ContactPoint position)
    {
        if (Trace?.State is not ("ready" or "throwing"))
        {
            return;
        }
        Trace!.State = "moving";
        Trace.Action = "SeekCover";
        Trace.MoveRequested = true;
        Trace.Accepted = false;
        _moveOrigin = position;
        Trace.Reason = "relocate-native-cover-move";
        _movingAt = _progressAt = now;
        _nextMoveOrder = now;
        _bestRemaining = (Goal - Origin).Length;
    }

    public bool Observe(RelocationFrame f, OutdoorRelocationConfig c)
    {
        if (!Active)
        {
            return false;
        }
        var t = Trace!;
        // Capture the last movement sample even if this tick also reveals a threat.
        if (t.State == "moving" && f.Route == RelocationRoute.ToSelectedCover && f.Position.Finite)
        {
            t.DistanceMoved = (f.Position - _moveOrigin).Length;
            t.MovementObserved |= f.NativeMoveStarted && t.DistanceMoved > .5;
        }
        string why = Gate(f, c, true);
        if (why.Length == 0 && f.Visible && t.State != "moving")
        {
            why = "relocate-visible-threat";
        }
        if (why.Length == 0 && (f.Now < _lastTime || f.Target != t.Target))
        {
            why = "relocate-contact-changed";
        }
        if (why.Length == 0 && f.Now - _started >= c.SessionTimeout)
        {
            why = "relocate-session-timeout";
        }

        if (why.Length == 0 && t.State == "moving")
        {
            double remaining = (f.Position - Goal).Length;
            if (f.Route == RelocationRoute.Replaced)
            {
                why = "relocate-native-route-replaced";
            }
            else
            {
                if (AtDestination(f.Position))
                {
                    t.Arrived = f.NativeMoveStarted;
                    _holdAt = f.Now;
                    t.State = "holding";
                    t.Reason = "relocate-holding-new-cover";
                }
                else if (f.Now - _movingAt > c.MoveTimeout)
                {
                    why = "relocate-move-timeout";
                }
                else if (remaining < _bestRemaining - .25)
                {
                    _bestRemaining = remaining;
                    _progressAt = f.Now;
                }
            }
        }
        t.Elapsed = Math.Max(0, f.Now - _started);
        if (Holding)
        {
            t.HoldElapsed = Math.Max(0, f.Now - _holdAt);
            t.ValidFor = Math.Max(0, Math.Min(t.HoldSeconds - t.HoldElapsed, c.SessionTimeout - t.Elapsed));
            if (why.Length == 0 && t.HoldElapsed > t.HoldSeconds)
            {
                why = "relocate-hold-complete";
            }
        }
        t.Speed = Valid(f.Speed) ? f.Speed : 0;
        t.ContactAge = Valid(f.ContactAge) ? f.ContactAge : 0;
        _lastTime = f.Now;
        if (why.Length > 0)
        {
            End(why);
            return false;
        }
        return true;
    }

    public void End(string reason)
    {
        End(reason, _lastTime);
    }

    public void End(string reason, double now)
    {
        _holdRoll = null;
        if (Trace != null)
        {
            if (Active && (Trace.ThrowAccepted || Trace.MoveRequested))
            {
                Trace.SharedCooldownUntil = _cooldown.AfterSession(now);
            }
            Trace.State = Trace.Arrived ? "arrived" : "ended";
            Trace.Reason = reason;
            Trace.ValidFor = 0;
        }
    }

    public void Clear(string reason)
    {
        Clear(reason, _lastTime);
    }

    public void Clear(string reason, double now)
    {
        End(reason, now);
        History.Clear();
    }
}
