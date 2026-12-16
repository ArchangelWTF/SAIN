using System.Collections.Generic;

namespace SAIN.SAINComponent.Classes.Info;

// Holds only magazines actually dropped by this bot. Combat pauses preserve the queue.
internal sealed class MagazineRecovery<T>
    where T : class
{
    private readonly List<(string Id, T Item)> _pending = new();

    public int Count
    {
        get { return _pending.Count; }
    }

    public string Id
    {
        get { return _pending.Count > 0 ? _pending[0].Id : ""; }
    }

    public T? Item
    {
        get { return _pending.Count > 0 ? _pending[0].Item : null; }
    }

    public bool Remember(string id, T item)
    {
        foreach (var entry in _pending)
        {
            if (entry.Id == id)
            {
                return false;
            }
        }

        _pending.Add((id, item));
        return true;
    }

    public void Finish()
    {
        if (_pending.Count > 0)
        {
            _pending.RemoveAt(0);
        }
    }

    public void Clear()
    {
        _pending.Clear();
    }
}
