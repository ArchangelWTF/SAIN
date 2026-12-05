using SAIN.SAINComponent.Classes.WeaponFunction;

internal static class PersonalContactCases
{
    internal static void Run()
    {
        var cases = new (bool visible, float? seen, float? heard, ContactSource expected)[] {
            (true, null, null, ContactSource.Visible), (true, 20, 0, ContactSource.Visible),
            (false, null, null, ContactSource.None), (false, 0, null, ContactSource.Seen),
            (false, null, 0, ContactSource.Heard), (false, 3, 3, ContactSource.Seen),
            (false, 3.01f, null, ContactSource.None), (false, null, 3.01f, ContactSource.None),
            (false, 2, 1, ContactSource.Heard), (false, 1, 2, ContactSource.Seen),
            (false, -1, 2, ContactSource.Heard), (false, 2, float.NaN, ContactSource.Seen),
            (false, float.PositiveInfinity, null, ContactSource.None)
        };
        foreach (var c in cases)
            if (PersonalContactMemory.Latest(c.visible, c.seen, c.heard) != c.expected)
                throw new InvalidOperationException($"Unexpected personal contact source for {c}");
        Console.WriteLine($"{cases.Length} personal contact memory checks passed.");
    }
}
