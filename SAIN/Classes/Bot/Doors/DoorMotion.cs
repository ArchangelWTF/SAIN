using System;

namespace SAIN.SAINComponent.Classes.Mover;

internal static class DoorMotion
{
    internal const float SweepRadius = .12f;

    // Some EFT hinges sit at handle height. Keep the query inside the physical panel.
    internal static bool TrySweepHeights(float bottom, float top, out float lower, out float upper)
    {
        const float inset = SweepRadius + .03f;
        lower = bottom + inset;
        upper = top - inset;
        return float.IsFinite(lower) && float.IsFinite(upper) && lower <= upper;
    }

    public static double Delta(double from, double to)
    {
        return ((to - from) % 360 + 540) % 360 - 180;
    }

    public static bool Reversed(double shut, double open, double current)
    {
        return double.IsFinite(shut)
            && double.IsFinite(open)
            && double.IsFinite(current)
            && Math.Abs(Delta(shut, open)) > 20
            && Math.Abs(Delta(shut, current)) > 20
            && Math.Sign(Delta(shut, open)) != Math.Sign(Delta(shut, current));
    }

    public static double Away(double shut, double open)
    {
        return shut - Delta(shut, open);
    }

    public static double At(double from, double to, double elapsed, double duration)
    {
        return from + (to - from) * Math.Max(0, Math.Min(1, elapsed / duration));
    }
}
