using System.Diagnostics;

namespace SAIN.SAINComponent.Classes.WeaponFunction;

internal sealed class ProjectileFrameBudget
{
    private int _frame = -1;
    private int _count;
    private long _ticks;

    internal bool TryBegin(int frame)
    {
        if (_frame != frame)
        {
            _frame = frame;
            _count = 0;
            _ticks = 0;
        }

        if (_count >= 2 || _ticks >= Stopwatch.Frequency * .0005)
        {
            return false;
        }

        _count++;
        return true;
    }

    internal void Charge(long elapsed)
    {
        _ticks += elapsed;
    }
}
