using System;

namespace SAIN.SAINComponent.Classes.Decision;

// Both alternatives mean a brief wait. One draw buys at most one second, even at 100% probability.
internal sealed class SelfActionVariation
{
    private struct Opportunity
    {
        private bool sampled;
        private bool wait;
        private double start;

        public bool Hold(double now, double chance, Func<double> draw)
        {
            if (!(chance > 0) || !double.IsFinite(now))
            {
                return false;
            }
            if (!sampled || now < start || now >= start + 5)
            {
                start = now;
                sampled = true;
                wait = draw() < chance;
            }
            return wait && now < start + 1;
        }
    }

    private Opportunity medical;
    private Opportunity reload;

    internal bool HoldReload(double now, double chance, double ammo, bool contact, Func<double> draw)
    {
        return contact && ammo >= .2 && ammo < .8 && reload.Hold(now, chance, draw);
    }

    internal bool HoldTreatment(double now, double chance, bool urgent, Func<double> draw)
    {
        return !urgent && medical.Hold(now, chance, draw);
    }
}
