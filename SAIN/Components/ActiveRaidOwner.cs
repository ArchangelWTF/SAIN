namespace SAIN.Components;

// A Unity destruction callback for the previous raid can arrive after Init for the next one.
internal static class ActiveRaidOwner<T>
    where T : class
{
    internal static T Current { get; private set; }

    internal static void Set(T owner)
    {
        Current = owner;
    }

    internal static void Release(T owner)
    {
        if (ReferenceEquals(Current, owner))
        {
            Current = null;
        }
    }
}
