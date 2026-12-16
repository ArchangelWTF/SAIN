using System;
using SAIN.Preset.Shared.Enums;

namespace SAIN.SAINComponent.Classes.Decision;

// COMET Hard scores a usable action against waiting. Waiting wins ties.
internal struct CombatCareChoice
{
    internal double Health;
    internal double Quiet;
    internal double Distance;
    internal double SinceHit;
    internal int Meds;
    internal bool Visible;
    internal bool Footsteps;
    internal bool Cover;
    internal bool Exposed;
    internal bool Running;
    internal bool LegsHold;
    internal bool CoverTowardEnemy;

    internal ESelfActionType Choose(bool firstAid, bool stim, bool surgery)
    {
        double Clamp(double x)
        {
            return Math.Max(0, Math.Min(1, x));
        }

        double safe = Clamp((Quiet - 3) / 15) * .5 + Clamp((Distance - 10) / 30) * .5;
        double close = Clamp((30 - Distance) / 25) * Clamp((25 - Quiet) / 15);
        double best = .31 + .45 * close + (Footsteps ? .25 : 0) + (Visible ? .2 : 0);
        var choice = ESelfActionType.None;

        void Consider(bool usable, ESelfActionType action, double score)
        {
            if (usable && score > best)
            {
                best = score;
                choice = action;
            }
        }

        double bias =
            Meds >= 3 ? .1
            : Meds <= 1 && Health > .35 ? -.1
            : 0;
        Consider(
            firstAid,
            ESelfActionType.FirstAid,
            bias
                + .2
                + .5 * (1 - Health)
                + (Cover ? .2 : 0)
                + .3 * safe
                - (Visible ? .6 : 0)
                - (Footsteps ? .55 : 0)
                - (SinceHit < 2 ? .3 : 0)
                - (Exposed ? .4 : 0)
                - (Running ? (LegsHold ? .2 : .5) : 0)
                - .35 * close
                - (CoverTowardEnemy ? .5 : 0)
        );
        Consider(
            stim && Health <= .35,
            ESelfActionType.Stims,
            .3 + .4 * (1 - Health) + (Visible ? (Cover ? .1 : -.25) : 0) - (Exposed && !Cover ? .2 : 0) - (SinceHit < .5 ? .2 : 0)
        );
        Consider(
            surgery,
            ESelfActionType.Surgery,
            .1
                + .4 * safe
                + (Cover ? .15 : 0)
                - (Visible ? .8 : 0)
                - (Footsteps ? .7 : 0)
                - (Quiet < 10 ? .3 : 0)
                - (Exposed ? .5 : 0)
                - (CoverTowardEnemy ? .5 : 0)
        );
        return choice;
    }

    internal readonly struct ReloadOptions(double reload, double hold, double pistol)
    {
        internal bool ReloadBeforeHold
        {
            get { return reload >= hold; }
        }

        internal bool PistolBeforeHold
        {
            get { return pistol > 0 && pistol > hold; }
        }

        internal bool PistolFirst
        {
            get { return PistolBeforeHold && pistol > reload; }
        }

        internal bool PistolFallback(bool empty, bool recentContact, double distance)
        {
            return PistolBeforeHold || empty && recentContact && distance <= 30;
        }
    }

    internal static double AmmoRatio(int loaded, int capacity)
    {
        return (double)loaded / capacity;
    }

    internal static ReloadOptions RankReload(
        double ratio,
        bool visible,
        bool cover,
        double age,
        double distance,
        bool looking,
        bool busy,
        bool incoming
    )
    {
        bool ducked = !visible && !cover && age < 2 && distance < 25;
        bool keepUp = ducked && ratio >= .3;
        double reload =
            .15
            + .7 * (1 - ratio) * (1 - ratio)
            + (cover || !visible && !ducked ? .25 : 0)
            + (busy && !visible ? .15 : 0)
            - (keepUp ? .15 : 0)
            - (visible && !looking ? .1 : 0)
            - (looking ? .35 : 0)
            - (distance < 10 && visible ? .2 : 0)
            - (incoming && visible ? .15 : 0);
        double hold =
            .2
            + .4 * ratio
            + (looking ? .3 : 0)
            + (busy && visible ? .25 : 0)
            + (visible && !looking ? .2 : 0)
            + (distance < 10 && visible ? .15 : 0)
            + (keepUp ? .15 : 0)
            - (
                ratio <= .02 ? .6
                : ratio < .1 ? .25
                : 0
            );
        double pistol =
            visible && distance < 30 ? .2 + .6 * (1 - ratio) + (distance < 15 ? .2 : 0) + (looking ? .15 : 0) - (ratio > .1 ? .6 : 0) : 0;
        return new ReloadOptions(reload, hold, pistol);
    }
}
