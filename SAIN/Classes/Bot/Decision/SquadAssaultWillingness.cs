using System;

namespace SAIN.SAINComponent.Classes.Decision;

internal sealed class SquadAssaultWillingness
{
    private string target;
    private object owner;
    private double next;
    private double roll;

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
        if (!ReferenceEquals(owner, group) || target != contact || now >= next || now < next - 20)
        {
            owner = group;
            target = contact;
            next = now + 20;
            roll = draw();
        }
        return roll < chance;
    }
}
