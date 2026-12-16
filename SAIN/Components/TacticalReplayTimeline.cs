using System;

namespace SAIN.Components;

internal sealed class TacticalReplayTimeline
{
    internal const int Gas = 0;
    internal const int Flash = 1;
    internal const int Stim = 2;
    internal const int Medical = 3;
    private const int DoorRole = 4;
    private const int Reservation = 5;
    private readonly string[] _activities = new string[6];
    private readonly Action<string, string, string> _publish;
    private bool _search;
    private string _fake;

    internal TacticalReplayTimeline(Action<string, string, string> publish)
    {
        _publish = publish;
    }

    internal void Gesture(string action, string reason = null)
    {
        if (action != null)
        {
            _publish("gesture", action, reason);
        }
    }

    internal void Activity(int slot, string next)
    {
        string previous = _activities[slot];
        if (previous == next)
        {
            return;
        }

        _activities[slot] = next;
        if (previous != null)
        {
            _publish("end", previous, null);
        }

        if (next != null)
        {
            _publish("start", next, null);
        }
    }

    internal void Close()
    {
        for (int i = 0; i < _activities.Length; i++)
        {
            Activity(i, null);
        }
    }

    internal void Maneuver(string feature, string stage)
    {
        if (stage == null)
        {
            return;
        }

        if (feature == "W04" && stage.StartsWith("dropped ", StringComparison.Ordinal))
        {
            _publish("magazine", "DroppedMagazine", stage.Substring(8));
        }
        else if (feature == "W11" && stage.StartsWith("completed ", StringComparison.Ordinal))
        {
            int end = stage.IndexOf(' ', 10);
            _publish("magazine", "RecoveredMagazine", end < 0 ? stage.Substring(10) : stage.Substring(10, end - 10));
        }
        else
        {
            Gesture(TacticalReplayActions.Maneuver(feature, stage));
        }
    }

    internal void Door(string receipt, string plan, string step)
    {
        if (receipt.StartsWith("door.start.", StringComparison.Ordinal))
        {
            _search = receipt.StartsWith("door.start.search.", StringComparison.Ordinal);
            if (plan == "Clear")
            {
                Gesture(TacticalReplayActions.Door("door.clear.preparing", _search));
            }
        }

        if (receipt == "reservation.acquired")
        {
            Activity(Reservation, "ReservedDoor");
        }

        if (receipt == "reservation.released")
        {
            Activity(Reservation, null);
        }

        if (receipt == "fakeStim.started" || receipt == "fakeHeal.started")
        {
            _fake = receipt.Substring(0, 8);
        }

        if (receipt == "fakeMedical.returnedUnspent" && _fake != null)
        {
            Gesture(TacticalReplayActions.Door(_fake + ".returnedUnspent", _search));
            _fake = null;
        }

        if (receipt.StartsWith("step.", StringComparison.Ordinal))
        {
            Activity(
                DoorRole,
                step != "Hold"
                    ? null
                    : plan switch
                    {
                        "Ambush" => "WatchingDoorExit",
                        "RearGuard" => "GuardingDoorRear",
                        "Overwatch" => "CoveringDoorEntry",
                        _ => null,
                    }
            );
        }

        if (receipt.StartsWith("door.end.", StringComparison.Ordinal))
        {
            Activity(DoorRole, null);
            _search = false;
            _fake = null;
        }

        Gesture(TacticalReplayActions.Door(receipt, _search));
    }
}
