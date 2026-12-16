using System;
using System.Collections.Generic;

namespace SAIN.SAINComponent.Classes.Tactics.Contact;

public sealed class OutcomeConfig
{
    internal OutcomeConfig CopyForReplay()
    {
        return (OutcomeConfig)MemberwiseClone();
    }

    public bool Enabled { get; set; } = true;
    public double EvaluationWindow { get; set; } = 6;
    public int MinimumResults { get; set; } = 2;
    public double PenaltyCap { get; set; } = 10;
    public double BonusCap { get; set; } = 5;
    public double Retention { get; set; } = 30;

    public void Validate()
    {
        TacticValue.Range(EvaluationWindow, 2, 12, nameof(EvaluationWindow));
        TacticValue.Range(MinimumResults, 2, 8, nameof(MinimumResults));
        TacticValue.Range(PenaltyCap, 0, 20, nameof(PenaltyCap));
        TacticValue.Range(BonusCap, 0, 10, nameof(BonusCap));
        TacticValue.Range(Retention, 5, 60, nameof(Retention));
    }
}

// Own state and already perceived contact only. No enemy health or live hidden position.
public sealed class OutcomeFrame
{
    public double Now;
    public double ContactAge;
    public double ContactLifetime = 25;
    public double Health = 1;
    public string Target = "";
    public string Action = "";
    public int Instance;
    public bool Scoped = true;
    public bool HasContact = true;
    public bool Owned;
    public bool Hurt;
    public bool Visible;
    public bool ForcedRetreat;
    public bool Paused;
    public ContactPoint Origin;
    public ContactPoint Known;
    public ContactPoint Destination;
    public bool HasDestination;
    public bool Protected;
    public bool ExposureKnown;
    public double Exposure;

    public int RangeBand
    {
        get
        {
            return (Known - Origin).Length < 15 ? 0
                : (Known - Origin).Length < 40 ? 1
                : 2;
        }
    }
}

public sealed class OutcomeEffect
{
    public string Action { get; set; } = "";
    public int Results { get; set; }
    public int Favorable { get; set; }
    public int Unfavorable { get; set; }
    public double Delta { get; set; }
    public double Applied { get; set; }
    public string Refusal { get; set; } = "";

    public OutcomeEffect Copy()
    {
        return (OutcomeEffect)MemberwiseClone();
    }
}

public sealed class OutcomeTrace
{
    public string State { get; set; } = "idle";
    public string Reason { get; set; } = "outcome-no-attempt";
    public string Target { get; set; } = "";
    public int Instance { get; set; }
    public int Episode { get; set; }
    public string Action { get; set; } = "";
    public string Result { get; set; } = "pending";
    public double Elapsed { get; set; }
    public double Remaining { get; set; }
    public double ValidFor { get; set; }
    public double Age { get; set; }
    public double HealthLoss { get; set; }
    public double RecognizedDamage { get; set; }
    public bool Ambiguous { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double Z { get; set; }
    public string Choice { get; set; } = "";
    public string[] Alternatives { get; set; } = Array.Empty<string>();
    public OutcomeEffect[] Effects { get; set; } = Array.Empty<OutcomeEffect>();

    public OutcomeTrace Copy()
    {
        var t = (OutcomeTrace)MemberwiseClone();
        t.Effects = Array.ConvertAll(Effects, x => x.Copy());
        t.Alternatives = (string[])Alternatives.Clone();
        return t;
    }
}

// A single observer. Value-only bounded history; never saved as gameplay knowledge.
public sealed class TacticalOutcomes
{
    private sealed class Attempt
    {
        internal OutcomeFrame Start = null!;
        internal double Began;
        internal double Deadline;
        internal double Last;
        internal double ProtectedSince = -1;
        internal double Damage;
        internal double HealthLoss;
        internal bool Ambiguous;
        internal int Id;
    }

    private sealed class Result
    {
        internal OutcomeFrame Context = null!;
        internal double At;
        internal int Sign;
    }

    private readonly List<Result> _history = new();
    private Attempt? _active;
    private OutcomeFrame? _latch;
    private double _last = -1;
    private double _detachedSince = -1;
    private double _lastResultAt = -1;
    private int _nextEpisode;
    public OutcomeTrace Trace { get; private set; } = new();

    public int HistoryCount
    {
        get { return _history.Count; }
    }

    public bool HasAttempt
    {
        get { return _active != null; }
    }

    public static bool Finite(double x)
    {
        return !double.IsNaN(x) && !double.IsInfinity(x);
    }

    internal static bool RecognizedAttacker(
        double contactAge,
        double lifetime,
        bool visible,
        double personalSightAge,
        bool heardGunshot,
        double personalSoundAge
    )
    {
        return Finite(lifetime)
            && contactAge >= 0
            && contactAge < lifetime
            && (visible && personalSightAge is >= 0 and <= .5 || heardGunshot && personalSoundAge is >= 0 and <= .75);
    }

    public static bool Supported(string a)
    {
        return a is "Hold" or "Shoot" or "Push" or "Search" or "Flank" or "Cover" or "FallBack";
    }

    private static bool Near(ContactPoint a, ContactPoint b, double horizontal, double vertical = 1)
    {
        var d = a - b;
        return a.Finite && b.Finite && d.X * d.X + d.Z * d.Z <= horizontal * horizontal && Math.Abs(d.Y) <= vertical;
    }

    private static bool SameEnemy(OutcomeFrame a, OutcomeFrame b)
    {
        return a.Target == b.Target && a.Instance == b.Instance;
    }

    private static bool Context(OutcomeFrame a, OutcomeFrame b)
    {
        return SameEnemy(a, b)
            && a.Visible == b.Visible
            && a.Hurt == b.Hurt
            && a.RangeBand == b.RangeBand
            && Near(a.Origin, b.Origin, 3)
            && Near(a.Known, b.Known, 3)
            && a.HasDestination == b.HasDestination
            && (!a.HasDestination || Near(a.Destination, b.Destination, 2));
    }

    private static bool Continuous(OutcomeFrame a, OutcomeFrame b)
    {
        return SameEnemy(a, b)
            && a.Action == b.Action
            && Near(a.Known, b.Known, 3)
            && a.HasDestination == b.HasDestination
            && (!a.HasDestination || Near(a.Destination, b.Destination, 2));
    }

    private static OutcomeFrame Copy(OutcomeFrame f)
    {
        return new()
        {
            Now = f.Now,
            Target = f.Target,
            Instance = f.Instance,
            Action = f.Action,
            Origin = f.Origin,
            Known = f.Known,
            Destination = f.Destination,
            HasDestination = f.HasDestination,
            Visible = f.Visible,
            Hurt = f.Hurt,
            Health = f.Health,
            Exposure = f.Exposure,
            ExposureKnown = f.ExposureKnown,
            Protected = f.Protected,
            ContactLifetime = f.ContactLifetime,
        };
    }

    public void Clear(string reason = "outcome-ended")
    {
        if (_history.Count == 0 && _active == null && _latch == null && Trace.State == "ended" && Trace.Reason == reason)
        {
            return;
        }
        _history.Clear();
        _active = null;
        _latch = null;
        _last = _detachedSince = _lastResultAt = -1;
        Trace = Trace.Copy();
        Trace.State = "ended";
        Trace.Reason = reason;
        Trace.Result = "neutral";
        Trace.Effects = Array.Empty<OutcomeEffect>();
        Trace.ValidFor = Trace.Remaining = 0;
    }

    public void Retain(ISet<string> known)
    {
        for (int i = _history.Count - 1; i >= 0; i--)
        {
            if (!known.Contains(_history[i].Context.Target))
            {
                _history.RemoveAt(i);
            }
        }
        if (_active != null && !known.Contains(_active.Start.Target))
        {
            Clear("outcome-native-forgetting");
        }
    }

    public void Hit(double now, string recognizedTarget, int instance, double damage)
    {
        if (
            _active == null
            || !Finite(now)
            || !Finite(damage)
            || damage <= 0
            || now < _active.Began
            || now > _active.Deadline
            || now - _active.Last > .35
        )
        {
            return;
        }
        if (recognizedTarget == _active.Start.Target && instance == _active.Start.Instance)
        {
            _active.Damage += damage;
        }
        else
        {
            _active.Ambiguous = true;
        }
    }

    public OutcomeTrace Observe(OutcomeFrame f, OutcomeConfig c)
    {
        if (!c.Enabled || !f.Scoped)
        {
            Clear("outcome-out-of-scope");
            return Trace;
        }
        if (
            !Finite(f.Now)
            || !Finite(f.ContactAge)
            || !Finite(f.ContactLifetime)
            || !Finite(f.Health)
            || f.Health < 0
            || f.Health > 1
            || (f.ExposureKnown && (!Finite(f.Exposure) || f.Exposure < 0 || f.Exposure > 1))
            || !f.Origin.Finite
            || !f.Known.Finite
            || (f.HasDestination && !f.Destination.Finite)
            || !f.HasContact
            || f.Target.Length == 0
            || f.ContactAge < 0
            || f.ContactAge >= f.ContactLifetime
            || f.ContactLifetime <= 0
        )
        {
            Clear("outcome-contact-ended-or-invalid");
            return Trace;
        }
        for (int i = _history.Count - 1; i >= 0; i--)
        {
            if (
                f.Now - _history[i].At >= c.Retention
                || (_history[i].Context.Target == f.Target && _history[i].Context.Instance != f.Instance)
            )
            {
                _history.RemoveAt(i);
            }
        }
        bool gap = _last >= 0 && (f.Now < _last || f.Now - _last > .35);
        _last = f.Now;
        if (_active != null && (gap || !SameEnemy(_active.Start, f)))
        {
            Resolve(f, c, "neutral", gap ? "outcome-sampling-gap" : "outcome-target-changed");
        }
        if (gap)
        {
            _latch = Copy(f);
            _detachedSince = -1;
        }
        if (_active != null)
        {
            var a = _active;
            a.HealthLoss = Math.Max(a.HealthLoss, Math.Max(0, a.Start.Health - f.Health));
            bool retreat =
                a.Damage > 0 && a.HealthLoss > 0 && !a.Ambiguous && f.ForcedRetreat && (!f.Owned || f.Action != a.Start.Action || f.Paused);
            if (f.Now > a.Deadline)
            {
                Resolve(f, c, "neutral", "outcome-window-inconclusive");
            }
            else if (retreat)
            {
                Resolve(f, c, "unfavorable", "outcome-hit-forced-retreat");
            }
            else if (!f.Owned || f.Paused || !Continuous(a.Start, f))
            {
                Resolve(f, c, "neutral", "outcome-interrupted-or-context-changed");
            }
            else
            {
                a.Last = f.Now;
                // Arrival alone is not success. Require a real cover, lower observed exposure and a stable second without damage.
                bool safer =
                    (a.Start.Action is "Cover" or "FallBack")
                    && a.Start.HasDestination
                    && a.Start.ExposureKnown
                    && a.Start.Exposure >= .5
                    && f.ExposureKnown
                    && f.Exposure <= .25
                    && f.Protected
                    && Near(f.Origin, a.Start.Destination, 1.5)
                    && a.HealthLoss == 0
                    && a.Damage == 0
                    && !a.Ambiguous;
                if (!safer)
                {
                    a.ProtectedSince = -1;
                }
                else if (a.ProtectedSince < 0)
                {
                    a.ProtectedSince = f.Now;
                }
                if (a.ProtectedSince >= 0 && f.Now - a.ProtectedSince >= 1)
                {
                    Resolve(f, c, "favorable", "outcome-protection-confirmed");
                }
                else if (f.Now - a.Began >= c.EvaluationWindow)
                {
                    Resolve(f, c, "neutral", "outcome-window-inconclusive");
                }
                else
                {
                    Trace = Snapshot(a, f, c);
                }
            }
        }
        // Once evaluated, a continuous action never becomes a new trial just because its timer elapsed.
        if (_latch != null)
        {
            if (!f.Owned || !Continuous(_latch, f))
            {
                if (_detachedSince < 0)
                {
                    _detachedSince = f.Now;
                }
                if (f.Now - _detachedSince >= .5)
                {
                    _latch = null;
                    _detachedSince = -1;
                }
            }
            else
            {
                _detachedSince = -1;
            }
        }
        if (_active == null && _latch == null && f.Owned && !f.Paused && Supported(f.Action))
        {
            _active = new Attempt
            {
                Start = Copy(f),
                Began = f.Now,
                Deadline = f.Now + c.EvaluationWindow,
                Last = f.Now,
                Id = ++_nextEpisode,
            };
            Trace = Snapshot(_active, f, c);
        }
        Trace.ValidFor = Trace.State == "ended" || Trace.Target != f.Target || Trace.Instance != f.Instance ? 0 : .35;
        if (_active == null && _lastResultAt >= 0)
        {
            Trace.Age = Math.Max(0, f.Now - _lastResultAt);
            Trace.Remaining = Math.Max(0, c.Retention - Trace.Age);
        }
        return Trace;
    }

    private OutcomeTrace Snapshot(Attempt a, OutcomeFrame f, OutcomeConfig c)
    {
        return new()
        {
            State = "observing",
            Reason = "outcome-observed-execution",
            Target = a.Start.Target,
            Instance = a.Start.Instance,
            Episode = a.Id,
            Action = a.Start.Action,
            Elapsed = Math.Max(0, f.Now - a.Began),
            Remaining = Math.Max(0, c.EvaluationWindow - (f.Now - a.Began)),
            ValidFor = .35,
            HealthLoss = a.HealthLoss,
            RecognizedDamage = a.Damage,
            Ambiguous = a.Ambiguous,
            X = a.Start.Origin.X,
            Y = a.Start.Origin.Y,
            Z = a.Start.Origin.Z,
        };
    }

    private void Resolve(OutcomeFrame f, OutcomeConfig c, string result, string reason)
    {
        var a = _active!;
        Trace = Snapshot(a, f, c);
        Trace.State = "resolved";
        Trace.Result = result;
        Trace.Reason = reason;
        Trace.Remaining = c.Retention;
        _lastResultAt = f.Now;
        if (result != "neutral")
        {
            if (_history.Count >= 32)
            {
                _history.RemoveAt(0);
            }
            _history.Add(
                new Result
                {
                    Context = a.Start,
                    At = f.Now,
                    Sign = result == "favorable" ? 1 : -1,
                }
            );
        }
        _latch = a.Start;
        _active = null;
    }

    public OutcomeTrace Review(OutcomeFrame f, IEnumerable<(string Action, ContactPoint? Destination)> options, OutcomeConfig c)
    {
        var t = new OutcomeTrace
        {
            State = "review",
            Reason = "outcome-comparable-results",
            Target = f.Target,
            Instance = f.Instance,
            ValidFor = .35,
            Remaining = Math.Min(c.Retention, Math.Max(0, f.ContactLifetime - f.ContactAge)),
            X = f.Origin.X,
            Y = f.Origin.Y,
            Z = f.Origin.Z,
        };
        if (
            !c.Enabled
            || !f.Scoped
            || !f.HasContact
            || !Finite(f.Now)
            || !Finite(f.ContactAge)
            || f.ContactAge < 0
            || !Finite(f.ContactLifetime)
            || f.ContactAge >= f.ContactLifetime
            || !f.Origin.Finite
            || !f.Known.Finite
            || f.Target.Length == 0
        )
        {
            t.ValidFor = t.Remaining = 0;
            return t;
        }
        var effects = new List<OutcomeEffect>(7);
        var q = Copy(f);
        int count = 0;
        foreach (var option in options)
        {
            if (count++ == 7)
            {
                break;
            }
            q.Action = option.Action;
            q.HasDestination = option.Destination.HasValue;
            q.Destination = option.Destination ?? default;
            int good = 0;
            int bad = 0;
            foreach (var x in _history)
            {
                if (f.Now >= x.At && f.Now - x.At < c.Retention && x.Context.Action == q.Action && Context(x.Context, q))
                {
                    if (x.Sign > 0)
                    {
                        good++;
                    }
                    else
                    {
                        bad++;
                    }
                }
            }
            int matches = good + bad;
            double delta = matches >= c.MinimumResults ? (good * c.BonusCap - bad * c.PenaltyCap) / matches : 0;
            effects.Add(
                new OutcomeEffect
                {
                    Action = q.Action,
                    Results = matches,
                    Favorable = good,
                    Unfavorable = bad,
                    Delta = delta,
                    Refusal = matches < c.MinimumResults ? "outcome-insufficient-comparable-results" : "",
                }
            );
        }
        t.Effects = effects.ToArray();
        return t;
    }
}
