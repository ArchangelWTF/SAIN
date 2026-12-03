"""Use the bot's executing door when its inventory action happened at a nearby link."""
import math


def other_door_feints(events, staged_link, hostile):
    for drawn in events:
        data = drawn["data"]
        link = data.get("door")
        if (drawn["kind"] != "door-action" or data.get("action") != "fakeNade.drawn"
                or not isinstance(link, int) or link < 0 or link == staged_link):
            continue
        nearby = [r for r in events if drawn["t"] - 3 <= r["t"] <= drawn["t"] + 4]
        bodies = [r for r in nearby if r["kind"] == "door-body" and r["data"].get("activeDoor") == link
                  and r["data"].get("target") == hostile and r["data"].get("nativeDecision") == "DoorTactic"]
        before = next((r for r in reversed(bodies) if r["t"] < drawn["t"] and r["data"].get("ready")
                       and r["data"].get("item")), None)
        if not before:
            continue
        held = next((r for r in bodies if before["t"] < r["t"] <= drawn["t"] + .4 and r["data"].get("grenade")
                     and r["data"].get("item") and r["data"]["item"] != before["data"]["item"]), None)
        if not held:
            continue
        issued = next((r for r in nearby if drawn["t"] <= r["t"] and r["kind"] == "door-action"
                       and r["data"].get("door") == link and r["data"].get("action") == "fakeNade.putAwayOnLand"), None)
        if not issued:
            continue
        ready = next((r for r in bodies if r["t"] > max(held["t"], issued["t"]) and r["data"].get("ready")
                      and r["data"].get("item") == before["data"]["item"]), None)
        if ready and not any(r["kind"] == "projectile" for r in nearby if before["t"] <= r["t"] <= ready["t"]):
            yield link, (before, held, drawn, issued, ready)


def other_door_interruptions(events, staged_link, hostile):
    for cue in events:
        data = cue["data"]
        link = data.get("link")
        if (cue["kind"] != "door-input" or data.get("type") != "interrupt-visible"
                or data.get("stagedLink") != staged_link or data.get("hostile") != hostile
                or not isinstance(link, int) or link < 0 or link == staged_link):
            continue
        nearby = [r for r in events if cue["t"] - .5 <= r["t"] < cue["t"] + 7]
        # A fresh door acquisition ends the original attribution window.
        stop = next((r["t"] for r in nearby if r["t"] > cue["t"] and r["kind"] == "door-action"
                     and r["data"].get("action", "").startswith("door.start.")), math.inf)
        actions = {r["data"]["action"]: r for r in nearby if r["kind"] == "door-action"
                   and r["data"].get("door") == link and cue["t"] <= r["t"] < stop}
        start = actions.get("emergencyRetreat.start")
        branch = actions.get("emergencyRetreat.move") or actions.get("emergencyRetreat.hold")
        if not start or not branch or branch["t"] < start["t"]:
            continue
        bodies = [r for r in nearby if r["kind"] == "door-body" and r["t"] < stop
                  and r["data"].get("target") == hostile and r["data"].get("activeDoor") in (link, -1)]
        held = next((r for r in bodies if r["t"] <= start["t"] and r["data"].get("activeDoor") == link
                     and r["data"].get("grenade") is True), None)
        seen = next((r for r in bodies if abs(r["t"] - start["t"]) <= .6 and r["data"].get("visible")
                     and r["data"].get("ready") is False), None)
        moving = branch["data"]["action"] == "emergencyRetreat.move"
        selected = [r for r in bodies if branch["t"] - .15 <= r["t"] and
                    r["data"].get("nativeDecision") == ("Retreat" if moving else "Freeze")]
        if not held or not seen or not selected or selected[0]["t"] > branch["t"] + .6:
            continue
        first = selected[0]
        for sample in selected[1:]:
            delta = math.dist(sample["data"]["position"], first["data"]["position"])
            if sample["t"] - first["t"] < .15 or (delta >= .18) != moving:
                continue
            ready = next((r for r in bodies if r["t"] >= sample["t"] and r["data"].get("ready")), None)
            if ready:
                yield link, (start, seen, branch, first, sample, ready)
            break
