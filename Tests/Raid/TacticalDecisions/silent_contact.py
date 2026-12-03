"""Find a continuous native P08 walk in a single actor/target/episode's telemetry."""
from math import dist, isfinite


def point(value):
    return (isinstance(value, (list, tuple)) and len(value) == 3 and
            all(type(n) in (float, int) and isfinite(n) for n in value))


def natural_sound_walk(trace):
    contacts = [r for r in trace if r["kind"] == "tactic-contact"]
    for action in trace:
        detail = action["data"]
        if (action["kind"] != "tactic-search" or detail.get("stage") != "silent-search" or
                detail.get("running") is not False or detail.get("action") != "Search"):
            continue
        samples = (r for r in contacts if r["t"] >= action["t"])
        first = next(samples, None)
        if not first or first["t"] - action["t"] > 1:
            continue
        start = first["data"]
        age = start.get("contactAge")
        mark = start.get("mark")
        body = start.get("position")
        if (not point(mark) or not point(body) or start.get("heard") is not True or
                start.get("observed") is not False or start.get("visible") is not False or
                start.get("visited") is not False or start.get("running") is not False or
                start.get("action") != "Search" or type(age) not in (int, float) or
                not isfinite(age) or age < 15):
            continue
        initial_distance = dist(body, mark)
        previous = first
        for sample in samples:
            data = sample["data"]
            position, current_mark = data.get("position"), data.get("mark")
            elapsed = sample["t"] - previous["t"]
            if (not 0 < elapsed <= 1.25 or not point(position) or not point(current_mark) or
                    dist(current_mark, mark) > .5 or dist(previous["data"]["position"], position) > 2.5):
                break
            distance = dist(position, mark)
            if data.get("visible") is True:
                # The last sight update must still point at the same physical mark.
                if (data.get("visited") is True and data.get("observed") is True and distance <= 2 and
                        initial_distance - distance >= 1 and previous is not first and
                        data.get("action") and data["action"] != "Search"):
                    return action, first, previous, sample
                break
            if (data.get("visible") is not False or data.get("observed") is not False or
                    data.get("running") is not False or data.get("action") != "Search"):
                break
            previous = sample
    return ()
