using System;
using SAIN.Preset.Shared.GlobalSettings.Categories.General;

namespace SAIN.SAINComponent.Classes.Memory;

public sealed class EnvironmentTrace
{
    public string Reported { get; set; } = "unknown";
    public bool? AiIndoorZone { get; set; }
    public bool? EftIndoor { get; set; }
    public string Source { get; set; } = "unavailable";
    public bool Conflict { get; set; }
    public double Age { get; set; }
    public string Ceiling { get; set; } = "not-checked";
    public double? CeilingHeight { get; set; }
    public double? CeilingAge { get; set; }
    public double CheckedDistance { get; set; }
    public string ProbeReason { get; set; } = "not-requested";
    public string Purpose { get; set; } = "context";
    public string Influence { get; set; } = "observation-only";
    public double ValidFor { get; set; }
}

public readonly struct CeilingResult
{
    public readonly string State;
    public readonly string Reason;
    public readonly double? Height;

    public CeilingResult(string state, string reason, double? height = null)
    {
        State = state;
        Reason = reason;
        Height = height;
    }
}

// Own-position observations only. No world objects, contacts or inferred cover are retained.
public sealed class EnvironmentContext
{
    private double _sampledAt = double.NegativeInfinity;
    private double _sampleX;
    private double _sampleY;
    private double _sampleZ;
    private double _roofAt = double.NegativeInfinity;
    private double _attemptAt = double.NegativeInfinity;
    private double _roofX;
    private double _roofY;
    private double _roofZ;
    private double _range;
    private bool? _aiIndoorZone;
    private bool? _eftIndoor;
    private CeilingResult _roof = new("not-checked", "not-requested");

    public void Clear()
    {
        _sampledAt = _roofAt = _attemptAt = double.NegativeInfinity;
        _aiIndoorZone = _eftIndoor = null;
        _roof = new("not-checked", "not-requested");
        _range = 0;
    }

    private static bool Valid(
        double now,
        double a,
        double px,
        double py,
        double pz,
        double qx,
        double qy,
        double qz,
        TacticalEnvironmentSettings c
    )
    {
        return double.IsFinite(now)
            && double.IsFinite(px)
            && double.IsFinite(py)
            && double.IsFinite(pz)
            && now >= a
            && now - a < c.Refresh
            && (px - qx) * (px - qx) + (py - qy) * (py - qy) + (pz - qz) * (pz - qz) < c.Movement * c.Movement;
    }

    public bool NeedsSample(double now, double px, double py, double pz, TacticalEnvironmentSettings c)
    {
        return !Valid(now, _sampledAt, px, py, pz, _sampleX, _sampleY, _sampleZ, c);
    }

    public bool NeedsCeiling(double now, double px, double py, double pz, TacticalEnvironmentSettings c)
    {
        return _range != c.CeilingDistance || !Valid(now, _roofAt, px, py, pz, _roofX, _roofY, _roofZ, c);
    }

    public void Observe(double now, double px, double py, double pz, bool? aiZone, bool? eftIndoor)
    {
        _sampledAt = now;
        _sampleX = px;
        _sampleY = py;
        _sampleZ = pz;
        _aiIndoorZone = aiZone;
        _eftIndoor = eftIndoor;
    }

    public void ObserveCeiling(double now, double px, double py, double pz, TacticalEnvironmentSettings c, CeilingResult result)
    {
        // Deferred work does not consume the cache lifetime; a later caller may retry.
        _attemptAt = now;
        _roofAt = result.State == "deferred" ? double.NegativeInfinity : now;
        _roofX = px;
        _roofY = py;
        _roofZ = pz;
        _range = c.CeilingDistance;
        _roof = result;
    }

    public EnvironmentTrace Read(double now, double px, double py, double pz, TacticalEnvironmentSettings c, string purpose = "context")
    {
        var t = new EnvironmentTrace { Purpose = purpose };
        if (!c.Enabled || NeedsSample(now, px, py, pz, c))
        {
            return t;
        }

        t.AiIndoorZone = _aiIndoorZone;
        t.EftIndoor = _eftIndoor;
        t.Age = now - _sampledAt;
        t.ValidFor = Math.Max(0, c.Refresh - t.Age);
        t.Source = _aiIndoorZone.HasValue
            ? (_eftIndoor.HasValue ? "ai-zone+eft-environment" : "ai-zone")
            : (_eftIndoor.HasValue ? "eft-environment" : "unavailable");
        // No AI zone is not positive outdoor evidence (notably on Factory).
        t.Conflict = _aiIndoorZone == true && _eftIndoor == false;
        t.Reported =
            t.Conflict ? "conflicting"
            : _aiIndoorZone == true || _eftIndoor == true ? "indoor"
            : _eftIndoor == false ? "outdoor"
            : "unknown";
        if (!NeedsCeiling(now, px, py, pz, c))
        {
            t.Ceiling = _roof.State;
            t.CeilingHeight = _roof.Height;
            t.CeilingAge = now - _roofAt;
            t.CheckedDistance = _range;
            t.ProbeReason = _roof.Reason;
            t.ValidFor = Math.Min(t.ValidFor, Math.Max(0, c.Refresh - (now - _roofAt)));
        }
        else if (_roof.State == "deferred" && Valid(now, _attemptAt, px, py, pz, _roofX, _roofY, _roofZ, c))
        {
            t.Ceiling = "deferred";
            t.ProbeReason = _roof.Reason;
            t.ValidFor = Math.Min(t.ValidFor, c.Refresh - (now - _attemptAt));
        }
        else if (_range > 0)
        {
            t.ProbeReason = "stale-or-moved";
        }

        return t;
    }
}

// One shared budget for all P10 consumers/bots, reset per rendered frame.
// Time is a soft cutoff between queries, not a promise about the cost of a Unity call.
public sealed class EnvironmentProbeBudget
{
    private int _frame = -1;
    private int _count;
    private double _elapsed;

    public bool TryBegin(int currentFrame)
    {
        if (currentFrame != _frame)
        {
            _frame = currentFrame;
            _count = 0;
            _elapsed = 0;
        }

        if (_count >= 4 || _elapsed >= .25)
        {
            return false;
        }

        _count++;
        return true;
    }

    public void Charge(double ms)
    {
        _elapsed += double.IsNaN(ms) || ms < 0 ? double.PositiveInfinity : ms;
    }

    public void Clear()
    {
        _frame = -1;
        _count = 0;
        _elapsed = 0;
    }
}

public static class CeilingClassifier
{
    // Inspect the nearest upward blocker. A wall side, vegetation or a dynamic prop is uncertain.
    // Never skip an uncertain first blocker and call a roof further above confirmed.
    public static CeilingResult Classify(bool saturated, bool hit, bool structural, double distance, double normalY, double range)
    {
        if (saturated)
        {
            return new("uncertain", "probe-saturated");
        }

        if (!hit)
        {
            return new("clear-to-limit", "no-hit-within-limit");
        }

        if (!structural || !double.IsFinite(distance) || distance <= 0 || distance > range || !double.IsFinite(normalY) || normalY > -.5)
        {
            return new("uncertain", "unconfirmed-overhead-obstacle");
        }

        return new("detected", "overhead-surface", distance);
    }
}
