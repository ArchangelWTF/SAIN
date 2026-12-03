"""Verify two simultaneous roles using the actual squad, body positions and native exits."""
from math import dist


def simultaneous_support(by_actor, episode, subject, link, target, teams, actions):
    for team in teams:
        group = team["data"]
        if (team["id"] != subject or group.get("link") != link or group.get("hostile") != target or
                not all(group.get(key) for key in ("sameNativeGroup", "sameSainGroup", "secondNativeGroup", "secondSainGroup"))):
            continue
        squad = (subject, group.get("ally"), group.get("secondAlly"))
        if not all(squad) or len({target, *squad}) != 4:
            continue
        for leader in squad:
            leader_actions = actions if leader == subject else [
                row for row in by_actor.get((episode, leader), [])
                if row["kind"] == "door-action" and row["data"].get("door") == link]
            allies = tuple(actor for actor in squad if actor != leader)
            proof = assigned_support(by_actor, episode, leader, link, target, team, allies, leader_actions)
            if proof:
                return proof
    return []


def assigned_support(by_actor, episode, leader, link, target, team, allies, actions):
    def role_intervals(actor, role, start):
        events = by_actor.get((episode, actor), [])
        starts = [row for row in events if row["kind"] == "door-action" and
                  row["data"].get("door") == link and row["data"].get("action") == "door.role.start." + role and
                  start <= row["t"] <= start + 3.1]
        for accepted in starts:
            end = next((row for row in events if row["t"] >= accepted["t"] and row["kind"] == "door-action" and
                        row["data"].get("door") == link and row["data"].get("action", "").startswith("door.end." + role + ".")), None)
            if not end:
                continue
            interval = []
            for row in events:
                data = row["data"]
                if row["kind"] != "door-body" or not accepted["t"] <= row["t"] <= end["t"]:
                    continue
                position, post = data.get("position"), data.get("supportPoint")
                held = (data.get("sessionDoor") == link and data.get("supportLeader") == leader and data.get("plan") == role and
                        data.get("step") == "Hold" and data.get("nativeDecision") == "DoorTactic" and data.get("target") == target and
                        position and post and dist(position, post) <= .75)
                if not held or interval and row["t"] - interval[-1]["t"] > .45:
                    if len(interval) >= 2:
                        yield accepted, interval, end
                    interval = []
                if held:
                    interval.append(row)
            if len(interval) >= 2:
                yield accepted, interval, end

    assigned = {}
    for action in actions:
        name = action["data"].get("action")
        if action["t"] >= team["t"] and name in ("door.role.overwatchAssigned", "door.role.rearGuardAssigned"):
            assigned.setdefault(name, []).append(action)
    for first in assigned.get("door.role.overwatchAssigned", []):
        for second in assigned.get("door.role.rearGuardAssigned", []):
            if abs(first["t"] - second["t"]) > .1:
                continue
            release = next((r for r in actions if r["t"] >= max(first["t"], second["t"]) and
                            r["data"].get("action") == "reservation.released"), None)
            if not release:
                continue
            for a,b in (allies, allies[::-1]):
                rear = list(role_intervals(b, "RearGuard", second["t"]))
                for accepted_a, hold_a, end_a in role_intervals(a, "Overwatch", first["t"]):
                    for accepted_b, hold_b, end_b in rear:
                        if release["t"] > min(end_a["t"], end_b["t"]) + .15:
                            continue
                        a_before = [r for r in hold_a if r["t"] <= release["t"]]
                        b_before = [r for r in hold_b if r["t"] <= release["t"]]
                        if not a_before or not b_before:
                            continue
                        start = max(a_before[0]["t"], b_before[0]["t"])
                        stop = min(a_before[-1]["t"], b_before[-1]["t"])
                        if stop-start < .75:
                            continue
                        owner = next((row for row in by_actor.get((episode,leader),[]) if row["kind"]=="door-body" and
                                      start <= row["t"] <= stop and row["data"].get("activeDoor")==link and
                                      row["data"].get("nativeDecision")=="DoorTactic" and row["data"].get("target")==target), None)
                        if owner:
                            return [team,first,second,accepted_a,accepted_b,a_before[0],b_before[0],
                                    owner,a_before[-1],b_before[-1],release,end_a,end_b]
    return []
