"""Verify an occupied and vacated native entry lane, with one identified ally."""


def audit_entry_blocker(events, actor, setup):
    door = setup["door"]
    ally = None
    selected = occupied = collision = rejected = None
    for event in events:
        data = event["data"]
        kind = event["kind"]
        if kind == "door-team" and data.get("link") == setup["link"]:
            if data.get("sameNativeGroup") and data.get("sameSainGroup") and data.get("leader") == actor:
                ally = data.get("ally")
            continue
        if data.get("door") != door:
            continue
        phase = data.get("phase")
        if kind == "transit":
            if phase == "entry-selected":
                selected = event
                occupied = collision = rejected = None
            elif occupied and phase in {"entry-approach-or-exit-blocked", "entry-corridor-blocked", "entry-swing-blocked"}:
                rejected = event
            elif phase in {"entry-native-breach-observed", "entry-crossing", "entry-crossing-completed"}:
                selected = occupied = collision = rejected = None
        if kind != "entry-blocker" or not selected or not ally or ally in (actor, setup["hostile"]) or data.get("ally") != ally:
            continue
        if phase == "occupied" and data.get("collider"):
            occupied = event
        elif phase == "refusal" and occupied and rejected and data.get("collider") == occupied["data"]["collider"]:
            collision = event
        elif phase == "vacated" and collision and data.get("collider") == 0 and data.get("geometry") == "clear":
            yield selected, occupied, rejected, collision, event
            selected = occupied = collision = rejected = None
