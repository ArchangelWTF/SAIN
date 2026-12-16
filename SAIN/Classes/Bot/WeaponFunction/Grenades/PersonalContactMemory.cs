namespace SAIN.SAINComponent.Classes.WeaponFunction;

internal enum ContactSource
{
    None,
    Visible,
    Seen,
    Heard,
}

internal static class PersonalContactMemory
{
    internal static ContactSource Latest(bool visible, float? seenAge, float? heardAge)
    {
        if (visible)
        {
            return ContactSource.Visible;
        }

        bool seen = seenAge is >= 0f and <= 3f;
        bool heard = heardAge is >= 0f and <= 3f;
        if (seen && (!heard || seenAge <= heardAge))
        {
            return ContactSource.Seen;
        }

        return heard ? ContactSource.Heard : ContactSource.None;
    }
}
