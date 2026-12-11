"""Cross-check the ordered observations of the two Factory witnesses."""
import json
import sys
from pathlib import Path

from verify_network import load, verdicts


def events(rows, kind):
    return [(t, d) for t, k, d in rows if k == kind]


def late_door(host, observer):
    joined = events(observer, "joined")
    for start, state in events(host, "before-arrival"):
        if state["remotePresent"] or not joined or start >= joined[0][0]:
            continue
        door = state["id"]
        republished = min((t for t, d in events(host, "published-door") if d["id"] == door), default=float("inf"))
        applied = any(start < t < republished and d["id"] == door and d["applied"]
                      and abs(d["angle"] - state["angle"]) < .5 for t, d in events(observer, "received-door"))
        return door, applied
    return None, False


def closed_samples(rows, door, start):
    return sum(d["id"] == door and start + 1.5 < t < start + 6 and d["state"] == "Shut"
               and abs(d["angle"]) < .5 for t, d in events(rows, "door"))


def concurrent_closes(host, observer, door):
    result = []
    packets = [(t, d) for t, d in events(observer, "door-packet") if d["id"] == door]
    for start, action in events(host, "host-human-interaction"):
        if action["id"] != door or action["action"] != "Close":
            continue
        for client_time, local in events(observer, "client-interaction"):
            if (local["id"] != door or local["human"] != action["human"] or local["action"] != "Close"
                    or abs(start - client_time) > 1):
                continue
            revision = max((d["revision"] for t, d in packets if d["kind"] == 2 and t < client_time), default=0)
            cancelled = next((d for t, d in packets if d["kind"] == 3 and d["revision"] > revision
                              and start - .2 < t < start + 2), None)
            h, o = (closed_samples(rows, door, start) for rows in (host, observer))
            if revision and cancelled and h and o:
                result.append(dict(human=action["human"], revision=cancelled["revision"], hostSamples=h, observerSamples=o))
    return result


def confirmed_throws(host, observer):
    result = []
    effects = events(host, "squad-throw-effect")
    for released_at, shot in effects:
        if shot["stage"] != "released-with-holder" or not shot["item"] or not shot["holder"] or shot["holder"] == shot["actor"]:
            continue
        def same_grenade(d):
            return d["item"] == shot["item"] and d["human"] == shot["human"]
        request = next((t for t, d in effects if same_grenade(d) and d["stage"] == "requested"
                        and d["actor"] == shot["actor"] and 0 <= released_at - t < 10), None)
        if request is None:
            continue
        holding = any(same_grenade(d) and d["stage"] == "holding" and d["actor"] == shot["holder"]
                      and request <= t <= released_at for t, d in effects)
        contact = next((d for t, d in events(host, "remote-contact") if d["human"] == shot["human"]
                        and d["bot"] in (shot["actor"], shot["holder"]) and not d["ai"] and (d["hit"] or d["nearShot"])
                        and 0 <= request - t < 20), None)
        trigger = any(d["human"] == shot["human"] and d["target"] in (shot["actor"], shot["holder"])
                      and 0 <= request - t < 35 for t, d in events(observer, "client-trigger"))
        if holding and contact and trigger:
            result.append(dict(actor=shot["actor"], human=shot["human"], holder=shot["holder"], item=shot["item"],
                               stage=shot["stage"], nativeHit=contact["hit"], nearShot=contact["nearShot"],
                               requestedAt=request, releasedAt=released_at))
    return result


def check(folder):
    base = verdicts(folder)
    host, observer = (load(folder, role) for role in ("Headless", "Observer"))
    door, applied = late_door(host, observer)
    return dict(group=base["group"], door=door, issuedBeforeJoin=bool(door), initialAppliedBeforeRepublish=applied,
                concurrentHuman=concurrent_closes(host, observer, door), movement=base["features"].get("C06"),
                attributedThrows=confirmed_throws(host, observer))


if __name__ == "__main__":
    result = json.dumps(check(Path(sys.argv[1])), indent=2)
    if len(sys.argv) > 2:
        Path(sys.argv[2]).write_text(result + "\n", encoding="utf-8")
    print(result)
