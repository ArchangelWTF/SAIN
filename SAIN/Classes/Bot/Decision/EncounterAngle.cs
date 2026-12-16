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
    private readonly float[] appearances = new float[10];
    private int count;
    private Vector3 vantage;
    private Vector3 anchor;
    private OpeningEvidence opening;
    private float last = -1;
    private float visibleSince = -1;
    private float hiddenSince = -1;
    private bool armed = true;
    private bool wasVisible;
    internal float LastSeen { get; private set; } = -1;
    internal float Bonus { get; private set; }

    internal int Count
    {
        get { return count; }
    }

    internal bool MatchesContact(Vector3 observer, Vector3 contact, EncounterAngleSettings settings)
    {
        return count > 0 && Near(vantage, observer, 2, .75f) && Near(anchor, contact, settings.PositionTolerance, settings.HeightTolerance);
    }

    // At sight loss EFT can update LastSeenPlace to just behind the cover. Verify
    // the opening where the bot actually saw the target while it remains relevant.
    internal Vector3 OpeningProbePoint(bool visible, Vector3 observer, Vector3 contact, EncounterAngleSettings settings)
    {
        return !visible && MatchesContact(observer, contact, settings) ? anchor : contact;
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
            last < 0
            || now < last
            || (count > 0 && (!Near(vantage, eye, 2, .75f) || visible && !Near(anchor, seen, s.PositionTolerance, s.HeightTolerance)))
        )
        {
            count = 0;
            armed = true;
            wasVisible = false;
            visibleSince = hiddenSince = -1;
            vantage = eye;
        }
        else if (now - last > .35f)
        {
            visibleSince = hiddenSince = -1;
            armed = false;
        }
        last = now;
        int expired = 0;
        while (expired < count && now - appearances[expired] > s.Window)
        {
            expired++;
        }
        if (expired > 0)
        {
            Array.Copy(appearances, expired, appearances, 0, count - expired);
            count -= expired;
        }
        if (!watching)
        {
            visibleSince = hiddenSince = -1;
            wasVisible = armed = false;
            return;
        }
        if (visible)
        {
            LastSeen = now;
            if (!wasVisible || visibleSince < 0)
            {
                if (hiddenSince >= 0 && now - hiddenSince >= s.SightLoss)
                {
                    armed = true;
                }
                visibleSince = now;
            }
            hiddenSince = -1;
            if (evidence.Surface != 0 && now - visibleSince >= s.SightConfirmation)
            {
                if (count > 0 && !opening.Matches(evidence, s))
                {
                    count = 0;
                    armed = false;
                }
                if (armed)
                {
                    if (count == 0)
                    {
                        opening = evidence;
                        anchor = seen;
                        vantage = eye;
                    }
                    if (count == appearances.Length)
                    {
                        count--;
                        Array.Copy(appearances, 1, appearances, 0, count);
                    }
                    appearances[count++] = now;
                    armed = false;
                }
            }
        }
        else
        {
            if (wasVisible || hiddenSince < 0)
            {
                hiddenSince = now;
            }
            visibleSince = -1;
            if (
                personalLatest
                && count >= s.Appearances
                && now - appearances[0] < s.Window
                && now - LastSeen < s.Retention
                && Near(anchor, seen, s.PositionTolerance, s.HeightTolerance)
                && opening.Matches(evidence, s)
            )
            {
                Bonus = s.ScoreCap;
            }
        }
        wasVisible = visible;
    }
}
