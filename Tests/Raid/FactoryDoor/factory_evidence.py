"""Replay one native C01 trial using only observed Factory door evidence."""
import argparse
from datetime import datetime, timezone
import json
import math
from pathlib import Path
import sys


def as_utc(value):
    if isinstance(value, str):
        try:
            value = datetime.fromisoformat(value.replace("Z", "+00:00"))
        except ValueError:
            return None
    if not isinstance(value, datetime) or value.tzinfo is None:
        return None
    return value.astimezone(timezone.utc)


def _number(value):
    return type(value) in (float, int) and math.isfinite(value)


def pass_window(samples):
    # Lose continuity if we missed frames or a displacement could be a teleport.
    # Coordinates are relative to the fixed doorway, positive on the starting side.
    previous = None
    pending_until = None
    closed_at = None
    shut = interacted = opened = through_opening = False
    for now, row in samples:
        values = [row.get(k) for k in ("side", "lateral", "y", "halfWidth")]
        if not all(_number(v) for v in values):
            previous = None
            continue
        side, lateral, y, width = values
        if not .2 <= width <= 2 or abs(y) > 1.2 or row.get("geometry") == "navmesh-link":
            previous = None
            continue
        if previous is not None:
            stamp, last_side, last_lat, last_y, last_angle, last_state = previous
            gap = (now - stamp).total_seconds()
            delta = math.dist((side, lateral, y), (last_side, last_lat, last_y))
            if gap <= 0 or gap > 1 or delta > min(3., gap * 12 + .25):
                previous = None
        if previous is None:
            shut = interacted = opened = through_opening = False
            pending_until = None
        state = row.get("doorState")
        if state == "Shut":
            if previous is not None and last_state != "Shut":
                # Another interaction is needed after a new closing cycle.
                shut = interacted = False
            opened = through_opening = False
            pending_until = None
            if not shut and side > .35:
                shut = True
                closed_at = now
        if shut:
            interacted |= row.get("ownInteraction") is True
            if state == "Open":
                # If someone else opened the door, a later attempt to close it cannot claim the opening.
                if not interacted:
                    shut = False
                opened = interacted
        angle = row.get("angleFromShut")
        if pending_until is not None and now.timestamp() > pending_until:
            through_opening = False
            pending_until = None
        if previous is not None and shut and interacted:
            stamp, last_side, last_lat, _, last_angle, _ = previous
            if last_side >= 0 > side:
                at_door = last_lat + (lateral - last_lat) * last_side / (last_side - side)
                # EFT can report Interacting until its animation finishes after the PMC has already crossed.
                swinging = (row.get("geometry") == "closed-leaf-collider" and row.get("doorState") == "Interacting"
                            and _number(last_angle) and _number(angle) and min(last_angle, angle) >= 45)
                through_opening = abs(at_door) <= width + .15 and (opened or swinging)
                pending_until = now.timestamp() + 2 if through_opening and not opened else None
            elif side > 0:
                through_opening = False
                pending_until = None
        if through_opening and opened and side < -.25:
            return closed_at, now
        previous = (now, side, lateral, y, angle, state)
    return None


def interaction_cap(commands, radius):
    qualified = [c for c in commands if c.get("ownInteraction") is True and c.get("blocked") is True
                 and c.get("state") in ("Shut", "Interacting")
                 and c.get("slowRadius") == radius and _number(c.get("routeDistanceM"))
                 and 0 <= c["routeDistanceM"] <= radius and _number(c.get("configuredCap"))
                 and .1 <= c["configuredCap"] <= .7 and all(_number(c.get(k)) for k in ("requested", "limit", "after"))
                 and c["requested"] > c["configuredCap"] + .01]
    capped = sum(abs(c["limit"] - c["configuredCap"]) <= .001 and c.get("sprint") is False for c in qualified)
    return {"status": "not-exercised" if not qualified else "observed" if capped == len(qualified) else "mismatch",
            "commandsDuringInteraction": len(commands), "eligibleBlockedCommands": len(qualified), "capped": capped,
            "maxPlayerSpeedAfter": max((c["after"] for c in qualified), default=None)}

def prepared_approach(proof):
    flags = ("bothPlanes", "subjectReleased", "hostileHeld", "panelMeasured", "routesCheckedFromSubject")
    if not isinstance(proof, dict) or not all(proof.get(key) is True for key in flags):
        return False
    side, lateral, width = (proof.get(key) for key in ("side", "lateral", "halfWidth"))
    return (all(_number(n) for n in (side, lateral, width)) and .2 <= width <= 2
            and 3 <= side <= 6.5 and abs(lateral) <= width + .05)


def observed_approach(row, profile, hostile, door):
    path = row.get("activeDoorPath")
    if not isinstance(path, dict) or (path.get("profileId"), path.get("targetId"), path.get("doorId")) != (profile, hostile, door):
        return False
    if (row.get("doorState") not in ("Shut", "Interacting") or not _number(row.get("side")) or row["side"] < 0
            or not all(path.get(k) is True for k in ("sainActive", "manual", "moving", "grounded", "sameLink"))
            or path.get("paused") is not False or path.get("cancelled") is not False):
        return False
    corner, count, links = (path.get(k) for k in ("corner", "corners", "voxelLinkCount"))
    return (all(type(v) is int for v in (corner, count, links)) and 0 <= corner < count <= 128 and 1 <= links <= 48
            and all(_number(path.get(k)) and 0 <= path[k] <= 12 for k in ("nativePlaneM", "panelPlaneM")))


def evaluate(result, setup, request):
    """C01 needs a distinct native action and the same actor physically opening and crossing."""
    scenario = "sain-factory-door"
    profile, door = result.get("botId"), result.get("doorId")
    session = result.get("session")
    if (result.get("testTarget") != "sain-port" or request.get("testTarget") != "sain-port"
            or result.get("scenario") != scenario or setup.get("scenario") != scenario or request.get("scenario") != scenario
            or request.get("featureIds") != ["F-C01"] or result.get("cometMvid") or not result.get("sainMvid")
            or result.get("map") != "factory4_day" or request.get("map") != "factory4_day"
            or not session or setup.get("session") != session or not profile or setup.get("subject") != profile
            or not setup.get("hostile") or setup["hostile"] == profile or not door
            or not request.get("profileId") or request["profileId"] != result.get("profileId")):
        raise ValueError("The controlled Factory identities do not match the native C01 trial")
    start, end = as_utc(result.get("triggerUtc")), as_utc(result.get("endUtc"))
    if not start or not end or start >= end:
        raise ValueError("Missing or invalid native Factory observation window")

    def scoped(row):
        return (isinstance(row, dict) and row.get("profileId") == profile and row.get("doorId") == door
                and (at := as_utc(row.get("utc"))) is not None and start <= at <= end)

    rows = [s.get("value") for s in result.get("samples", []) if isinstance(s, dict)]
    samples = sorted(((as_utc(r["utc"]), r) for r in rows if scoped(r) and r.get("geometry") == "closed-leaf-collider"),
                     key=lambda pair: pair[0])
    physical = pass_window(samples)
    events = [row for row in result.get("nativeDoorEvents") or [] if scoped(row)]
    verdict = dict(status="inconclusive", physicalPass=bool(physical),
                   samples=len(samples), actions=[row.get("reason") for row in events],
                   reason="The filmed PMC did not complete its own opening and crossing")
    settings = result.get("doorSettingsProof") or {}
    if (settings.get("restored") is not True or not all(_number(settings.get(key)) for key in ("before","applied","during","after"))
            or settings["before"] != settings["after"] or settings["during"] != settings["applied"]):
        verdict["reason"] = "Could not verify the C01 slowing radius during the capture and after restoring the preset"
        return verdict
    verdict["slowingRadiusM"] = settings["applied"]
    verdict["interactionCap"] = interaction_cap([r for r in result.get("nativeDoorSpeed") or [] if scoped(r)],
                                                 settings["applied"])
    verdict["controlledApproach"] = prepared_approach(result.get("nativeDoorSetup"))
    path_times = [at for at, row in samples if observed_approach(row, profile, setup["hostile"], door)]
    verdict["activeRouteSamples"] = len(path_times)
    if not verdict["controlledApproach"]:
        verdict["reason"] = "Could not verify the measured starting lane, both route planes, subject release and held opponent"
        return verdict
    if physical:
        first, last = physical
        # A first action may fire synchronously in WalkToPoint, before the next sensor frame.
        # Only grant that allowance when the pre-trigger camera frame already saw this door shut.
        if first == samples[0][0] and any(isinstance(r, dict) and r.get("profileId") == profile
                and r.get("doorId") == door and r.get("doorState") == "Shut"
                and r.get("geometry") == "closed-leaf-collider" and (at := as_utc(r.get("utc"))) is not None
                and 0 <= (start - at).total_seconds() <= .5 for r in rows):
            first = start
        acted = [as_utc(row["utc"]) for row in events if row.get("reason") in ("slowing", "recovery")
                 and first <= as_utc(row["utc"]) <= last]
        if acted and any(first <= at <= last and abs((at - action).total_seconds()) <= 1 for at in path_times for action in acted):
            verdict.update(status="pass", reason="Native C01 acted on the filmed PMC's active route through both door planes before its own crossing")
        elif acted:
            verdict["reason"] = "C01 acted, but the actor's current manual path through the link and leaf was not confirmed near that action"
        else:
            verdict["reason"] = "The filmed PMC opened and crossed, but no matching C01 action was recorded during that passage"
    return verdict


def replay(directory):
    def read(name):
        return json.loads((directory / name).read_text(encoding="utf-8-sig"))

    result, request, setup = read("result.json"), read("accepted.json"), read("setup.json")
    if result.get("reason") != "recorded" or not (result.get("stimulus") or "").startswith("ok "):
        return {"status": "inconclusive", "reason": "The controlled stimulus was not completed on camera"}
    return evaluate(result, setup, request)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path, help="Directory holding accepted.json, setup.json and result.json")
    try:
        verdict = replay(parser.parse_args().directory)
    except (OSError, ValueError, KeyError, TypeError) as error:
        print(f"Invalid trial evidence: {error}", file=sys.stderr)
        sys.exit(2)
    print(json.dumps(verdict, indent=2, allow_nan=False))
    sys.exit(0 if verdict["status"] == "pass" else 1)
