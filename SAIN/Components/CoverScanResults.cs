using System.Collections.Generic;

namespace SAIN.Components.CoverFinder;

// Keep the published list instance stable: the cover and movement systems can retain it.
internal sealed class CoverScanResults<T>
{
    internal List<T> Published { get; } = new(5);

    private readonly List<T> _working = new(5);
    private string _contact;

    internal bool Buffered
    {
        get { return _contact != null; }
    }

    internal List<T> Begin(string target)
    {
        _working.Clear();
        if (target == null || target != _contact)
        {
            Published.Clear();
        }

        _contact = target;
        return Buffered ? _working : Published;
    }

    internal void Complete()
    {
        if (!Buffered)
        {
            return;
        }

        Published.Clear();
        Published.AddRange(_working);
        _working.Clear();
    }

    internal void Clear()
    {
        _contact = null;
        Published.Clear();
        _working.Clear();
    }
}
