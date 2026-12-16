using System.Collections.Generic;

namespace SAIN.SAINComponent.Classes.Info;

// Holds only magazines actually dropped by this bot. Combat pauses preserve the queue.
internal sealed class MagazineRecovery<T>
    where T : class
{
    private readonly List<(string Id, T Item)> pending = new();

    public int Count
    {
        get { return pending.Count; }
    }

    public string Id
    {
        get { return pending.Count > 0 ? pending[0].Id : ""; }
    }

    public T? Item
    {
        get { return pending.Count > 0 ? pending[0].Item : null; }
    }

    public bool Remember(string id, T item)
    {
        foreach (var entry in pending)
        {
            if (entry.Id == id)
            {
                return false;
            }
        }
        pending.Add((id, item));
        return true;
    }

    public void Finish()
    {
        if (pending.Count > 0)
        {
            pending.RemoveAt(0);
        }
    }

    public void Clear()
    {
        pending.Clear();
    }
}
