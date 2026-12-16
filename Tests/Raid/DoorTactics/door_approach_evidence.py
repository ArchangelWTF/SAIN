"""Verify that a rejected door approach left the same bot free to take another action."""


def rejected_approaches(events, link, hostile, holder=None):
    causes = {"reservation.refused": ("doorClaimedBy", "declined-claimed-door"),
              "door.planFailed.noStackPointOnNavmesh": ("noStackPointOnNavmesh", "declined-unusable-frame")}
    found = set()
    for i, trigger in enumerate(events):
        data = trigger["data"]
        if trigger["kind"] != "door-action" or data.get("door") != link or data.get("action") not in causes:
            continue
        reason, variant = causes[data["action"]]
        if variant in found:
            continue
        rejected = None
        for j in range(i + 1, len(events)):
            other = events[j]
            if other["t"] - trigger["t"] > .85:
                break
            body = other["data"]
            if other["kind"] == "door-action":
                action = body.get("action", "")
                if action.startswith(("door.start.", "door.role.start.")) or action == "reservation.acquired":
                    break
                if (other["t"] - trigger["t"] <= .03 and body.get("door") in (-1,link)
                        and action in ("door.reject." + reason, "door.holdReject." + reason)):
                    rejected = other
            elif (holder and other["t"] - trigger["t"] <= .03 and other["kind"] == "door-contender" and
                  reason == "doorClaimedBy" and body.get("accepted") is False and body.get("link") == link and
                  body.get("leader") == holder and body.get("reason") == f"doorClaimedBy({holder})"):
                rejected = other
            if (rejected and other["kind"] == "door-body" and body.get("target") == hostile
                    and body.get("link") == link and body.get("activeDoor") == -1 and body.get("plan") == "None"
                    and body.get("nativeDecision") not in (None, "None", "DoorTactic")):
                found.add(variant)
                yield variant, (trigger, rejected, other)
                break
