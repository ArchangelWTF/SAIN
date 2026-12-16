using System;
using System.Collections.Generic;
using SAIN.Preset.Shared.GlobalSettings.Categories;

namespace SAIN.SAINComponent.Classes.Decision;

internal struct ThreatContact
{
    internal string Id;
    internal bool Visible;
    internal bool Facing;
    internal bool Pmc;
    internal bool Hurt;
    internal bool Footsteps;
    internal float Distance;
    internal float HitAt;
    internal float ShotAt;
    internal float HeardAge;
    internal float HeardDistance;

    private static float Age(float time, float now)
    {
        return time > 0 ? now - time : float.PositiveInfinity;
    }

    internal float HitAge(float now)
    {
        return Age(HitAt, now);
    }

    internal float FireAge(float now)
    {
        return Age(ShotAt, now);
    }

    internal float Score(float now, TacticalThreatSettings settings)
    {
        float hit = HitAge(now);
        float shot = FireAge(now);
        // Preserve the single-precision addition order of the zzap selector, including close ties.
        return (Visible ? .5f : 0)
            + (hit < settings.HitMemory ? 1f : 0)
            + (shot < settings.ShotMemory ? .6f : 0)
            + (Facing && Visible ? .2f : 0)
            + .6f * Math.Clamp(1 - Distance / 60f, 0, 1)
            + (hit < 10 || shot < 10 ? .25f : 0)
            + (Pmc ? .3f : 0);
    }

    internal float FlankBonus(ThreatContact other, TacticalThreatSettings settings)
    {
        if (other.Id == null || Id == other.Id)
        {
            return 0;
        }

        float flankRange = other.Distance * .6f;
        bool immediate = Distance < settings.ImmediateDistance;
        if (Visible)
        {
            return Distance <= settings.CloseDistance && (immediate || Distance < flankRange) ? 1.2f + (immediate ? .5f : 0) : 0;
        }

        return Footsteps && HeardAge <= settings.FootstepMemory && HeardDistance <= settings.FootstepDistance && HeardDistance <= flankRange
            ? 1f + (immediate ? .5f : 0)
            : 0;
    }
}

internal sealed class ThreatPriority
{
    private string _held;
    private float _holdUntil;

    internal void Reset()
    {
        _held = null;
        _holdUntil = 0;
    }

    internal int Choose(List<ThreatContact> contacts, int current, float now, TacticalThreatSettings settings)
    {
        if (!settings.Enabled)
        {
            Reset();
            return -1;
        }

        if (contacts.Count < 2)
        {
            return -1;
        }

        ThreatContact goal = current >= 0 ? contacts[current] : default;
        int best = -1;
        float bestScore = float.NegativeInfinity;
        for (int i = 0; i < contacts.Count; i++)
        {
            ThreatContact other = contacts[i];
            if (i == current || other.Id == null)
            {
                continue;
            }

            float flank = other.FlankBonus(goal, settings);
            float hit = other.HitAge(now);
            float shot = other.FireAge(now);
            if (hit > settings.HitMemory && shot > settings.ShotMemory && flank == 0)
            {
                continue;
            }

            if (goal.Visible && !other.Visible && hit > settings.HitMemory && flank == 0)
            {
                continue;
            }

            float score = other.Score(now, settings) + flank;
            if (score > bestScore)
            {
                best = i;
                bestScore = score;
            }
        }

        float currentScore = float.NegativeInfinity;
        if (goal.Id != null)
        {
            currentScore = goal.Score(now, settings) + .35f + (goal.Visible && goal.Hurt ? .3f : 0);
            if (best >= 0)
            {
                currentScore += goal.FlankBonus(contacts[best], settings);
            }
        }

        if (best >= 0 && bestScore > currentScore)
        {
            _held = contacts[best].Id;
            _holdUntil = now + settings.Commitment;
            return best;
        }

        if (goal.Id != null && _held == goal.Id)
        {
            if (goal.HitAge(now) < settings.HitMemory || goal.FireAge(now) < settings.ShotMemory)
            {
                _holdUntil = Math.Max(_holdUntil, now + 1);
            }

            if (now < _holdUntil)
            {
                return current;
            }
        }

        Reset();
        return -1;
    }
}
