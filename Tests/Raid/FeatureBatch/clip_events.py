"""Locate individual native actions in exact HORIZON frames independently of the final result."""
from bisect import bisect_left
from datetime import datetime


def _time(stamp):
    date = datetime.fromisoformat(stamp.replace("Z", "+00:00"))
    if date.tzinfo is None:
        raise ValueError("Clip and engine timestamps need a timezone")
    return date.timestamp()


def index_clip(clip, actor, frames, events):
    """Only indexed frames of the recorded actor can cover an event."""
    times = [_time(f["utc"]) for f in frames]
    renders = [int(f["unityFrame"]) for f in frames]
    if len(times) < 2 or any(b <= a for seq in (times, renders) for a, b in zip(seq, seq[1:])):
        raise ValueError("Invalid HORIZON frame order")
    output = []
    for row in events:
        if row.get("id") != actor:
            continue
        data = row.get("data") or {}
        kind = row.get("kind")
        if kind == "transit" and data.get("phase", "").startswith("entry-"):
            phase = data["phase"]
        elif kind == "door-action" and data.get("action", "").startswith("door.") and isinstance(data.get("door"), int) and data["door"] >= 0:
            phase = data["action"]
        else:
            continue
        stamp = _time(row["utc"])
        if not times[0] <= stamp <= times[-1]:
            continue
        i = bisect_left(times, stamp)
        i = min({max(0, i - 1), i}, key=lambda j: (abs(times[j] - stamp), j))
        if abs(times[i] - stamp) > .15:
            continue
        output.append({"clip": clip, "actor": actor, "door": data["door"], "kind": kind,
                       "phase": phase, "episode": row["episode"], "raidSeconds": row["t"],
                       "clipSeconds": round(stamp - times[0], 3), "frame": int(frames[i]["frame"]),
                       "unityFrame": renders[i]})
    return output
