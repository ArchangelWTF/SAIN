using System;

namespace SAIN.SAINComponent.Classes.Decision;

public enum CombatTactic
{
    Push,
    Grenade,
    Hold,
    Flank,
    Search,
    FallBack,
    Shoot,
    Cover,
}

internal struct CombatContact
{
    internal double Health;
    internal double Ammo;
    internal double Weakness;
    internal double ContactAge;
    internal double PathLength;
    internal double Cqb;
    internal double Long;
    internal double IdealRange;
    internal double Fear;
    internal double Caution;
    internal double Numbers;
    internal double VisibleMates;
    internal double KnownDistance;
    internal double FreezeDistance;
    internal double QuietSearchBonus;
    internal double EnemyDistance;
    internal double CoverDistance;
    internal double CurrentExposure;
    internal int Grenades;
    internal bool Busy;
    internal bool GrenadeOut;
    internal bool HoldsAngle;
    internal bool BrokeOffToCover;
    internal bool GrenadeReady;
    internal bool Indoor;
    internal bool Coming;
    internal bool InCover;
    internal bool OpenGround;
    internal bool MedicalRetreatBonus;
    internal bool Looking;
    internal bool RecentHit;
    internal bool CoverReachable;
}

// Per-bot storage preserves the original, unrounded order when an action temporarily becomes unavailable.
internal sealed class CombatRanking
{
    private readonly CombatTactic[] _order = new CombatTactic[6];
    private readonly double[] _scores = new double[8];

    internal int Count { get; private set; }

    internal CombatTactic this[int index]
    {
        get { return _order[index]; }
    }

    internal double Score(CombatTactic option)
    {
        return _scores[(int)option];
    }

    internal void Clear()
    {
        Count = 0;
    }

    // Apply preset weights before sorting, omitting disabled actions from the preference entirely.
    internal void ApplySettings(SAIN.Preset.Shared.GlobalSettings.Categories.General.GeneralSettings settings, bool visible)
    {
        int kept = 0;
        for (int i = 0; i < Count; ++i)
        {
            var tactic = _order[i];
            float weight = tactic switch
            {
                CombatTactic.Push => visible ? settings.VisiblePushWeight : settings.HiddenPushWeight,
                CombatTactic.Cover => settings.VisibleCoverWeight,
                CombatTactic.Shoot => settings.VisibleShootWeight,
                CombatTactic.Grenade => settings.HiddenGrenadeWeight,
                CombatTactic.Hold => settings.HiddenHoldWeight,
                CombatTactic.Flank => settings.HiddenFlankWeight,
                CombatTactic.Search => settings.HiddenSearchWeight,
                CombatTactic.FallBack => settings.HiddenFallBackWeight,
                _ => 0,
            };
            if (!(weight > 0) || !float.IsFinite(weight))
            {
                continue;
            }

            _order[kept++] = tactic;
            _scores[(int)tactic] *= Math.Min(weight, 3);
            if (!visible)
            {
                _scores[(int)tactic] = Math.Round(_scores[(int)tactic], 2);
            }
        }

        Count = kept;
        Sort();
    }

    internal void Add(CombatTactic option, double score)
    {
        _scores[(int)option] = score;
        _order[Count++] = option;
    }

    internal void ApplyHoldBonus(float bonus)
    {
        if (!(bonus > 0) || !float.IsFinite(bonus))
        {
            return;
        }

        for (int i = 0; i < Count; ++i)
        {
            if (_order[i] == CombatTactic.Hold)
            {
                _scores[(int)CombatTactic.Hold] += bonus;
                Sort();
                return;
            }
        }
    }

    internal void ApplyOutcome(CombatTactic tactic, double delta)
    {
        for (int i = 0; i < Count; ++i)
        {
            if (_order[i] == tactic)
            {
                _scores[(int)tactic] = Math.Max(0, _scores[(int)tactic] + delta);
                return;
            }
        }
    }

    internal void Sort()
    {
        for (int i = 1; i < Count; i++)
        {
            var option = _order[i];
            int pos = i;
            while (pos > 0 && Score(_order[pos - 1]) < Score(option))
            {
                _order[pos] = _order[pos - 1];
                pos--;
            }

            _order[pos] = option;
        }
    }

    internal void Prefer(int index)
    {
        var choice = _order[index];
        Array.Copy(_order, 0, _order, 1, index);
        _order[0] = choice;
    }

    internal void SwapFirst(int index)
    {
        (_order[0], _order[index]) = (_order[index], _order[0]);
    }

    internal void Retain(CombatTactic old, double margin, double? maximum = null)
    {
        if (Count == 0 || Score(old) < (maximum ?? Score(_order[0])) - margin)
        {
            return;
        }

        for (int i = 1; i < Count; i++)
        {
            if (_order[i] == old)
            {
                Array.Copy(_order, 0, _order, 1, i);
                _order[0] = old;
                break;
            }
        }
    }
}

// R_F's hidden and visible utility equations, as used in COMET. The score scale is shared with the raid observer.
internal static class CombatUtilityScores
{
    public static double Unit(double x)
    {
        return Math.Max(0, Math.Min(1, x));
    }

    public static double Clamp(double x, double low, double high)
    {
        return Math.Max(low, Math.Min(high, x));
    }

    internal static void Hidden(CombatRanking ranking, CombatContact s, double aggression, double heldFor, bool holdBanned)
    {
        double h = s.Health;
        double ammo = s.Ammo;
        double weak = s.Weakness;
        double age = s.ContactAge;
        double quiet = Unit((age - 8) / 12);
        double info = Unit(age / 30);
        double dist = Unit((s.PathLength - 5) / 35);
        double cqb = s.Cqb;
        double longGun = s.Long;
        double ideal = s.IdealRange;
        double fear = s.Fear;
        bool busy = s.Busy && !s.GrenadeOut;
        bool justLost = age < 3 && !s.HoldsAngle && !s.BrokeOffToCover;
        double push =
            .15 * cqb
            - .3 * longGun
            + .25
            + .3 * weak
            + (busy ? .25 : 0)
            + .15 * s.Numbers
            + .15 * aggression
            + .1 * quiet
            - (s.HoldsAngle ? .35 : 0)
            + (justLost ? .15 : 0)
            - (s.BrokeOffToCover ? .2 : 0)
            - .35 * (1 - h)
            - (ammo < .5 ? .3 : 0)
            - .15 * dist;
        double nade = 0;
        if (s.GrenadeReady)
        {
            nade =
                .3
                + .05 * Math.Min(s.Grenades, 3)
                + ((s.Grenades) >= 3 ? .1 : 0)
                + .4 * quiet
                + (busy ? .15 : 0)
                + (s.Indoor ? .1 : 0)
                + (s.HoldsAngle ? .1 : 0)
                - .25 * info;
        }

        double hold =
            .2 * longGun
            + .25
            + (s.Coming ? .35 : 0)
            + (s.InCover ? .25 : .05) * (1 - h)
            + (s.HoldsAngle ? .1 : 0)
            + .15 * (1 - aggression)
            - (justLost ? .05 : 0)
            + (s.InCover ? .1 : 0)
            - .3 * quiet;
        double flank = .2 + (s.HoldsAngle ? .3 : 0) + .15 * Math.Max(0, s.Numbers) + .1 * quiet - .2 * (1 - h);
        double search = -.15 * longGun + .15 + .35 * info + .1 * aggression - .2 * (1 - h);
        double fallBack =
            (longGun > .7 && s.PathLength < ideal * .4 ? .35 : 0)
            + .05
            + .45 * (1 - h)
            + (ammo < .25 ? .3 : 0)
            + (s.Numbers < 0 ? .25 * -s.Numbers : 0)
            + (s.MedicalRetreatBonus ? .2 : 0);
        if (s.GrenadeOut)
        {
            push -= .35;
            flank -= .15;
            search -= .25;
            fallBack += s.PathLength < 25 ? .3 : .1;
            hold += .1;
        }

        push -= .4 * fear;
        flank -= .1 * fear;
        hold += .2 * fear;
        fallBack += .5 * fear + (fear > .75 ? .4 : 0);
        if (!s.Coming)
        {
            hold -= Clamp((heldFor - 10) * .03, 0, .45);
        }

        if (!s.InCover && s.OpenGround)
        {
            hold -= .3;
        }

        if (!s.Coming && !s.HoldsAngle)
        {
            fallBack -= Clamp((age - 15) * .03, 0, .45);
        }

        hold -= .35 * Unit((s.KnownDistance - s.FreezeDistance) / Math.Max(1, s.FreezeDistance)) * (1 - .6 * longGun);
        double caution = s.Caution;
        push -= caution * (s.OpenGround ? .80 : .55);
        if (s.InCover)
        {
            hold += .30 * caution;
        }
        else
        {
            fallBack += .28 * caution;
        }

        if (holdBanned)
        {
            hold = -1;
        }

        ranking.Clear();
        ranking.Add(CombatTactic.Push, 100 * push);
        ranking.Add(CombatTactic.Grenade, 100 * nade);
        ranking.Add(CombatTactic.Hold, 100 * hold);
        ranking.Add(CombatTactic.Flank, 100 * flank);
        ranking.Add(CombatTactic.Search, 100 * search + s.QuietSearchBonus);
        ranking.Add(CombatTactic.FallBack, 100 * fallBack);
        ranking.Sort();
    }

    internal static void Visible(CombatRanking ranking, CombatContact s, double aggression)
    {
        double h = s.Health;
        double ammo = s.Ammo;
        double weak = s.Weakness;
        double dist = s.EnemyDistance;
        double cover = s.CoverDistance;
        double cqb = s.Cqb;
        double longGun = s.Long;
        double ideal = s.IdealRange;
        double ratio = dist / Math.Max(1, ideal);
        double lk = s.Looking ? 1 : .3;
        double exposure = s.CurrentExposure;
        double fear = s.Fear;
        bool good = ratio > .5 && ratio < 1.6;
        bool tooClose = ratio < .35 && longGun > .7;
        bool tooFar = ratio > 2 && cqb > .7;
        double closeness = Unit((4 - cover) / 3);
        double near = Unit((30 - dist) / 20);
        double reachable = Unit((6 - cover) / 5);
        double runCost = cover > 12 ? 0 : Clamp(cover / 3.5, 0, 3) * (.15 + .2 * near) * lk;
        bool finish = weak >= .45 && dist < 30 && ammo >= .15;
        double shoot =
            .45
            + (s.Looking ? 0 : .25)
            + .15 * weak
            + (s.Busy ? .15 : 0)
            + .1 * s.VisibleMates
            + (good ? .15 : 0)
            - (tooClose ? .15 : 0)
            - (tooFar ? .2 : 0)
            - .3 * exposure * lk
            - (s.RecentHit ? .2 * closeness : 0)
            - (ammo < .15 ? (cover <= 8 ? .4 : .15) : 0)
            - .2 * (1 - h)
            + (finish ? .2 : 0);
        double coverScore =
            .1
            + .35 * (1 - h) * (.4 + .6 * reachable)
            + (ammo < .25 ? .35 : 0)
            + (s.RecentHit ? .1 * reachable + .15 * closeness : 0)
            + .3 * exposure * lk
            + .15 * (1 - aggression)
            + .2 * reachable
            - runCost
            - (cover > 12 ? (dist < 25 ? .7 : .35) : 0)
            - (s.Looking ? 0 : .2)
            + (cover <= 12 ? (tooClose ? .3 : 0) + (tooFar ? .2 : 0) : 0)
            - (finish ? .15 : 0)
            - (s.Busy && cover > 2 ? .25 : 0);
        double push =
            .1
            + .3 * weak
            + (s.Busy && !s.GrenadeOut ? .35 : 0)
            - (s.GrenadeOut ? .3 : 0)
            + .2 * aggression
            + .15 * s.VisibleMates
            + (dist < 12 ? .15 : 0)
            - .3 * (1 - h)
            - (ammo < .4 ? .3 : 0)
            - (dist > 30 ? .25 : 0)
            - (s.Looking && !s.Busy ? .1 : 0)
            + .15 * cqb
            - .25 * longGun
            - (tooClose ? .3 : 0);
        push -= .4 * fear;
        shoot -= .1 * fear;
        coverScore += .4 * fear + (fear > .75 ? .3 : 0);
        if (dist < 12 && cover > 3 && (s.Looking || s.RecentHit))
        {
            coverScore -= .6 + .3 * Unit((12 - dist) / 6);
        }

        double caution = s.Caution;
        push -= caution * (.55 + .25 * Unit(exposure));
        if (s.InCover)
        {
            shoot += .25 * caution;
        }
        else if (s.CoverReachable)
        {
            coverScore += .28 * caution;
        }

        ranking.Clear();
        ranking.Add(CombatTactic.Shoot, 100 * shoot);
        ranking.Add(CombatTactic.Cover, 100 * coverScore);
        ranking.Add(CombatTactic.Push, 100 * push);
        ranking.Sort();
    }
}
