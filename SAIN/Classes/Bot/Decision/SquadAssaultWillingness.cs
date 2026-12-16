using System;

namespace SAIN.SAINComponent.Classes.Decision;

internal sealed class SquadAssaultWillingness
{
    private string _target;
    private object _owner;
    private double _next;
    private double _roll;

    internal static double Chance(double baseline, double caution)
    {
        return Math.Clamp(baseline, 0, 1) * (1 - .75 * Math.Clamp(caution, 0, 1));
    }

    internal bool Accept(string contact, double now, double baseline, double caution, Func<double> draw, object group = null)
    {
        double chance = Chance(baseline, caution);
        if (chance >= 1)
        {
            return true;
        }

        if (!(chance > 0))
        {
            return false;
        }

        if (!ReferenceEquals(_owner, group) || _target != contact || now >= _next || now < _next - 20)
        {
            _owner = group;
            _target = contact;
            _next = now + 20;
            _roll = draw();
        }

        return _roll < chance;
    }
}
