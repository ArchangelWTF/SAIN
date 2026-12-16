using System;
using System.Numerics;
using SAIN.Preset.Shared.GlobalSettings.Categories;

namespace SAIN.SAINComponent.Classes.Decision;

internal readonly struct OpeningEvidence(int surface, int side, Vector3 edge, Vector3 normal)
{
    internal readonly int Surface = surface;
    internal readonly int Side = side;
    internal readonly Vector3 Edge = edge;
    internal readonly Vector3 Normal = normal;

    internal bool Matches(OpeningEvidence other, EncounterAngleSettings s)
    {
        return Surface != 0
            && Surface == other.Surface
            && Side == other.Side
            && EncounterAngle.Near(Edge, other.Edge, s.PositionTolerance, s.HeightTolerance)
            && Vector3.Dot(Normal, other.Normal) > .85f;
    }
}

// COMET E03. One observer and one native Enemy instance. Only personally seen positions enter this memory.
internal sealed class EncounterAngle
{
    private readonly float[] _appearances = new float[10];
    private int _count;
    private Vector3 _vantage;
    private Vector3 _anchor;
    private OpeningEvidence _opening;
    private float _last = -1;
    private float _visibleSince = -1;
    private float _hiddenSince = -1;
    private bool _armed = true;
    private bool _wasVisible;

    internal float LastSeen { get; private set; } = -1;
    internal float Bonus { get; private set; }

    internal int Count
    {
        get { return _count; }
    }

    internal bool MatchesContact(Vector3 observer, Vector3 contact, EncounterAngleSettings settings)
    {
        return _count > 0
            && Near(_vantage, observer, 2, .75f)
            && Near(_anchor, contact, settings.PositionTolerance, settings.HeightTolerance);
    }

    // At sight loss EFT can update LastSeenPlace to just behind the cover. Verify
    // the opening where the bot actually saw the target while it remains relevant.
    internal Vector3 OpeningProbePoint(bool visible, Vector3 observer, Vector3 contact, EncounterAngleSettings settings)
    {
        return !visible && MatchesContact(observer, contact, settings) ? _anchor : contact;
    }

    internal static bool Near(Vector3 a, Vector3 b, float horizontal, float vertical)
    {
        Vector3 d = a - b;
        return d.X * d.X + d.Z * d.Z <= horizontal * horizontal && Math.Abs(d.Y) <= vertical;
    }

    internal void Sample(
        float now,
        bool visible,
        bool personalLatest,
        bool watching,
        Vector3 eye,
        Vector3 seen,
        OpeningEvidence evidence,
        EncounterAngleSettings s
    )
    {
        Bonus = 0;
        if (
            _last < 0
            || now < _last
            || (_count > 0 && (!Near(_vantage, eye, 2, .75f) || visible && !Near(_anchor, seen, s.PositionTolerance, s.HeightTolerance)))
        )
        {
            _count = 0;
            _armed = true;
            _wasVisible = false;
            _visibleSince = _hiddenSince = -1;
            _vantage = eye;
        }
        else if (now - _last > .35f)
        {
            _visibleSince = _hiddenSince = -1;
            _armed = false;
        }

        _last = now;
        int expired = 0;
        while (expired < _count && now - _appearances[expired] > s.Window)
        {
            expired++;
        }

        if (expired > 0)
        {
            Array.Copy(_appearances, expired, _appearances, 0, _count - expired);
            _count -= expired;
        }

        if (!watching)
        {
            _visibleSince = _hiddenSince = -1;
            _wasVisible = _armed = false;
            return;
        }

        if (visible)
        {
            LastSeen = now;
            if (!_wasVisible || _visibleSince < 0)
            {
                if (_hiddenSince >= 0 && now - _hiddenSince >= s.SightLoss)
                {
                    _armed = true;
                }

                _visibleSince = now;
            }

            _hiddenSince = -1;
            if (evidence.Surface != 0 && now - _visibleSince >= s.SightConfirmation)
            {
                if (_count > 0 && !_opening.Matches(evidence, s))
                {
                    _count = 0;
                    _armed = false;
                }

                if (_armed)
                {
                    if (_count == 0)
                    {
                        _opening = evidence;
                        _anchor = seen;
                        _vantage = eye;
                    }

                    if (_count == _appearances.Length)
                    {
                        _count--;
                        Array.Copy(_appearances, 1, _appearances, 0, _count);
                    }

                    _appearances[_count++] = now;
                    _armed = false;
                }
            }
        }
        else
        {
            if (_wasVisible || _hiddenSince < 0)
            {
                _hiddenSince = now;
            }

            _visibleSince = -1;
            if (
                personalLatest
                && _count >= s.Appearances
                && now - _appearances[0] < s.Window
                && now - LastSeen < s.Retention
                && Near(_anchor, seen, s.PositionTolerance, s.HeightTolerance)
                && _opening.Matches(evidence, s)
            )
            {
                Bonus = s.ScoreCap;
            }
        }

        _wasVisible = visible;
    }
}
