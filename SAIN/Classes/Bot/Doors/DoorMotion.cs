using System;

namespace SAIN.SAINComponent.Classes.Mover;

internal static class DoorMotion
{
    public static double Delta(double from, double to) => ((to - from) % 360 + 540) % 360 - 180;

    public static bool Reversed(double shut, double open, double current) =>
        double.IsFinite(shut)
        && double.IsFinite(open)
        && double.IsFinite(current)
        && Math.Abs(Delta(shut, open)) > 20
        && Math.Abs(Delta(shut, current)) > 20
        && Math.Sign(Delta(shut, open)) != Math.Sign(Delta(shut, current));

    public static double Away(double shut, double open) => shut - Delta(shut, open);

    public static double At(double from, double to, double elapsed, double duration) =>
        from + (to - from) * Math.Max(0, Math.Min(1, elapsed / duration));
}
