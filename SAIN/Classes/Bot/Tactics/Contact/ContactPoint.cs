using System;

namespace SAIN.SAINComponent.Classes.Tactics.Contact;

public readonly struct ContactPoint
{
    public readonly double X,
        Y,
        Z;

    public ContactPoint(double x, double y, double z)
    {
        X = x;
        Y = y;
        Z = z;
    }

    public bool Finite => TacticValue.Finite(X) && TacticValue.Finite(Y) && TacticValue.Finite(Z);

    public static ContactPoint operator +(ContactPoint a, ContactPoint b) =>
        new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

    public static ContactPoint operator -(ContactPoint a, ContactPoint b) =>
        new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    public static ContactPoint operator *(ContactPoint a, double b) => new(a.X * b, a.Y * b, a.Z * b);

    public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);

    public double Dot(ContactPoint b) => X * b.X + Y * b.Y + Z * b.Z;
}

internal static class TacticValue
{
    internal static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

    internal static string[] KeepLast(string[] items, string added, int limit)
    {
        int kept = Math.Min(items.Length, limit - 1);
        var result = new string[kept + 1];
        Array.Copy(items, items.Length - kept, result, 0, kept);
        result[kept] = added;
        return result;
    }

    internal static void Range(double value, double minimum, double maximum, string name)
    {
        if (!Finite(value) || value < minimum || value > maximum)
            throw new ArgumentOutOfRangeException(name, value, $"Expected a value between {minimum} and {maximum}.");
    }
}
