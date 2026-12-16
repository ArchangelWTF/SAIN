using System;

namespace SAIN.SAINComponent.Classes.Decision;

// Both alternatives mean a brief wait. One draw buys at most one second, even at 100% probability.
internal sealed class SelfActionVariation
{
    private struct Opportunity
    {
        private bool _sampled;
        private bool _wait;
        private double _start;

        public bool Hold(double now, double chance, Func<double> draw)
        {
            if (!(chance > 0) || !double.IsFinite(now))
            {
                return false;
            }

            if (!_sampled || now < _start || now >= _start + 5)
            {
                _start = now;
                _sampled = true;
                _wait = draw() < chance;
            }

            return _wait && now < _start + 1;
        }
    }

    private Opportunity _medical;
    private Opportunity _reload;

    internal bool HoldReload(double now, double chance, double ammo, bool contact, Func<double> draw)
    {
        return contact && ammo >= .2 && ammo < .8 && _reload.Hold(now, chance, draw);
    }

    internal bool HoldTreatment(double now, double chance, bool urgent, Func<double> draw)
    {
        return !urgent && _medical.Hold(now, chance, draw);
    }
}
