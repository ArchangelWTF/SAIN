using System;

namespace SAIN.Interop;

public static partial class SAINExternal
{
    // Game-thread magazine lifecycle. Position is Unity world X/Y/Z when hasPosition is true.
    public static event Action<string, string, string, string, bool, float, float, float, float> TacticalMagazineEvent;

    internal static void RecordTacticalMagazine(
        string actor,
        string name,
        string item,
        string stage,
        bool hasPosition,
        float x,
        float y,
        float z,
        float time
    )
    {
        var handlers = TacticalMagazineEvent;
        if (handlers == null || !TacticalReplayFeed.Enabled)
        {
            return;
        }

        foreach (Action<string, string, string, string, bool, float, float, float, float> reader in handlers.GetInvocationList())
        {
            try
            {
                reader(actor, name, item, stage, hasPosition, x, y, z, time);
            }
            catch (Exception ex)
            {
                Logger.LogWarning("SAIN magazine observer failed: " + ex.Message);
            }
        }
    }

    // Game thread. Profile, nickname, kind (gesture/start/end/magazine), action, detail and
    // Unity realtime at execution. Subscribers must detach at the end of their raid.
    public static event Action<string, string, string, string, string, float> TacticalReplayEvent
    {
        add { TacticalReplayFeed.Subscribe(value); }
        remove { TacticalReplayFeed.Unsubscribe(value); }
    }
}

internal static class TacticalReplayFeed
{
    private static Action<string, string, string, string, string, float>[] _readers = Array.Empty<
        Action<string, string, string, string, string, float>
    >();

    internal static bool Enabled
    {
        get
        {
            var settings = SAINPlugin.LoadedPreset?.GlobalSettings.General;
            return settings == null || settings.RecordEssentialTactics || settings.RecordExtendedTactics;
        }
    }

    internal static bool Observed
    {
        get { return _readers.Length != 0 && Enabled; }
    }

    internal static void Subscribe(Action<string, string, string, string, string, float> reader)
    {
        if (reader == null || Array.IndexOf(_readers, reader) >= 0)
        {
            return;
        }

        var next = new Action<string, string, string, string, string, float>[_readers.Length + 1];
        Array.Copy(_readers, next, _readers.Length);
        next[_readers.Length] = reader;
        _readers = next;
    }

    internal static void Unsubscribe(Action<string, string, string, string, string, float> reader)
    {
        int index = Array.IndexOf(_readers, reader);
        if (index < 0)
        {
            return;
        }

        var next = new Action<string, string, string, string, string, float>[_readers.Length - 1];
        Array.Copy(_readers, next, index);
        Array.Copy(_readers, index + 1, next, index, next.Length - index);
        _readers = next;
    }

    internal static void Publish(string id, string name, string kind, string action, string detail, float time)
    {
        if (!Observed)
        {
            return;
        }

        foreach (var reader in _readers)
        {
            try
            {
                reader(id, name, kind, action, detail, time);
            }
            catch (Exception ex)
            {
                Logger.LogWarning("SAIN replay observer failed: " + ex.Message);
            }
        }
    }
}
