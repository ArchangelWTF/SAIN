using System.Collections.Generic;

namespace SAIN.Components.CoverFinder;

// Keep the published list instance stable: the cover and movement systems can retain it.
internal sealed class CoverScanResults<T>
{
    internal List<T> Published { get; } = new(5);
    private readonly List<T> working = new(5);
    private string contact;

    internal bool Buffered
    {
        get { return contact != null; }
    }

    internal List<T> Begin(string target)
    {
        working.Clear();
        if (target == null || target != contact)
        {
            Published.Clear();
        }
        contact = target;
        return Buffered ? working : Published;
    }

    internal void Complete()
    {
        if (!Buffered)
        {
            return;
        }
        Published.Clear();
        Published.AddRange(working);
        working.Clear();
    }

    internal void Clear()
    {
        contact = null;
        Published.Clear();
        working.Clear();
    }
}
