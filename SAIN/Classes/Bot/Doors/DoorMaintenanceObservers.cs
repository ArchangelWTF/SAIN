using System;
using System.Threading;

namespace SAIN.SAINComponent.Classes.Mover;

internal sealed class DoorMaintenanceObservers
{
    private readonly object _subscriptions = new();
    private Action<string, string, string> _handlers;
    private Delegate[] _snapshot = Array.Empty<Delegate>();
    private int _reportedFailure;

    internal void Subscribe(Action<string, string, string> handler)
    {
        if (handler == null)
        {
            return;
        }

        lock (_subscriptions)
        {
            _handlers += handler;
            Volatile.Write(ref _snapshot, _handlers.GetInvocationList());
        }
    }

    internal void Unsubscribe(Action<string, string, string> handler)
    {
        if (handler == null)
        {
            return;
        }

        lock (_subscriptions)
        {
            _handlers -= handler;
            Volatile.Write(ref _snapshot, _handlers?.GetInvocationList() ?? Array.Empty<Delegate>());
        }
    }

    internal void Publish(string feature, string doorId, string phase)
    {
        foreach (Action<string, string, string> notify in Volatile.Read(ref _snapshot))
        {
            try
            {
                notify(feature, doorId, phase);
            }
            catch (Exception ex)
            {
                Unsubscribe(notify);
                if (Interlocked.Exchange(ref _reportedFailure, 1) == 0)
                {
                    Logger.LogWarning($"Disabled a failing door maintenance observer ({notify.Method.Name}) for this bot: {ex}");
                }
            }
        }
    }
}
