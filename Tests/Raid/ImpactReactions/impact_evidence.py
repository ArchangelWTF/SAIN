"""Replay SAIN's native impact observations and summarize the recorded movement."""
import argparse
import json
import math
import sys
from datetime import datetime, timezone
from pathlib import Path


PORT_FEATURES = {"sain-a15": ["F-A15"], "sain-p07": ["F-P07", "F-A15"]}


def as_utc(value):
    instant = value if isinstance(value, datetime) else datetime.fromisoformat(value.replace("Z", "+00:00"))
    if instant.utcoffset() is None:
        raise ValueError("An explicit time zone is required")
    return instant.astimezone(timezone.utc)


def motion_summary(samples, profile_id, start, end):
    observed = []
    for row in samples:
        value = row["value"]
        if value.get("available") and value.get("profileId") == profile_id:
            observed.append((as_utc(row["utc"]), value))
    observed.sort(key=lambda pair: pair[0])
    before = [value for when, value in observed if when <= start]
    after = [value for when, value in observed if start <= when <= end]
    if not before or not after:
        return {"comparableSamples": False}
    baseline = before[-1]
    angles = [value["angleToShotOrigin"] for value in after if value.get("angleToShotOrigin") is not None]
    decision_before = baseline.get("decision")
    decisions_after = [value["decision"] for value in after if value.get("decision") is not None]
    horizontal_origin = (baseline["pos"][0], baseline["pos"][2])
    return {
        "comparableSamples": True, "samplesAfter": len(after),
        "maxDisplacementM": round(max(math.dist(baseline["pos"], value["pos"]) for value in after), 3),
        "maxHorizontalDisplacementM": round(max(math.dist(horizontal_origin, (v["pos"][0], v["pos"][2])) for v in after), 3),
        "decisionBefore": decision_before,
        "decisionChangedAfter": any(d != decision_before for d in decisions_after) if decision_before is not None and decisions_after else None,
        "inCoverBefore": baseline.get("inCover"), "inCoverObservedAfter": any(v.get("inCover") for v in after),
        "seekCoverObservedAfter": "SeekCover" in decisions_after,
        "newSeekCoverFromPreHitDecision": decision_before != "SeekCover" and "SeekCover" in decisions_after
        if decision_before is not None and decisions_after else None,
        "angleToShotOriginBeforeDeg": baseline.get("angleToShotOrigin"),
        "minAngleToShotOriginAfterDeg": min(angles, default=None),
    }


def verify_identity(result, setup, request):
    scenario = result.get("scenario")
    if (scenario not in PORT_FEATURES or request.get("scenario") != scenario
            or request.get("featureIds") != PORT_FEATURES[scenario]
            or request.get("testTarget") != "sain-port" or result.get("testTarget") != "sain-port"
            or result.get("cometMvid") or not result.get("sainMvid")
            or not request.get("profileId") or request["profileId"] != result.get("profileId")):
        raise ValueError("The request and result do not establish the same native SAIN trial")
    if (not result.get("session") or setup.get("session") != result["session"]
            or setup.get("scenario") != scenario):
        raise ValueError("The actor setup belongs to a different trial")


def matched_hit(stimulus, shooter):
    return isinstance(stimulus, str) and stimulus.startswith("ok synthetic-impact shooter=" + shooter + " ")


def exact_report(state, shooter):
    return (state["underFireEnemy"] == shooter and state["underFireSource"] == shooter
            and state["sound"] == "Shot" and state["danger"] is True and bool(state["place"])
            and all(error is not None and 0 <= error <= .1
                    for error in (state["underFireErrorM"], state["heardErrorM"])))


def role_evidence(role, victim, shooter):
    if (not role or (role.get("subject"), role.get("shooter")) != (victim, shooter)
            or not role.get("testRegistration") or role.get("restored") is not True
            or not 25 <= role["rangeM"] < 65
            or any(not matched_hit(role.get(key), shooter)
                   for key in ("standardStimulus", "registeredStimulus", "refreshedStimulus"))):
        return {"status": "inconclusive", "reason": "The controlled registration or its three matched hits were not established"}
    before, standard, first, second = (role[key] for key in ("before", "standard", "registered", "refreshed"))
    counts = [state["injuries"] - before["injuries"] for state in (standard, first, second)]
    exact = all(exact_report(state, shooter) for state in (first, second))
    if not standard["place"]:
        exact = exact and first["place"] == "Injury"
    near_guard = all(state["hit"] == before["hit"] for state in (standard, first, second))
    passed = counts == [0, 1, 2] and exact and near_guard
    return {"status": "pass" if passed else "fail", "counterDeltas": counts, "personalInjury": exact,
            "nearHitExcludedFromA15": near_guard, "roleRestored": True, "testRegistration": role["testRegistration"],
            "reason": "Controlled role registration, injury refresh, standard-role and near-hit controls verified"
                      if passed else "A verified near-hit stimulus produced an unexpected native response"}


def evaluate(result, setup, role=None):
    victim, shooter = setup["subject"], setup["hostile"]
    if not victim or result.get("botId") != victim or not shooter or shooter == victim:
        raise ValueError("Port impact pair identity mismatch")
    if result["scenario"] == "sain-p07":
        return role_evidence(role, victim, shooter)
    if result["scenario"] != "sain-a15":
        raise ValueError("Unsupported native impact scenario")
    start, end = as_utc(result["triggerUtc"]), as_utc(result["endUtc"])
    if end <= start:
        raise ValueError("A positive UTC observation window is required")
    samples = sorted((s for s in result["samples"] if s["value"].get("profileId") == victim
                      and s["value"].get("shooterId") == shooter and s["value"].get("nativeImpact")),
                     key=lambda s: as_utc(s["utc"]))
    before = [s["value"]["nativeImpact"] for s in samples if as_utc(s["utc"]) <= start]
    after = [s["value"]["nativeImpact"] for s in samples if start <= as_utc(s["utc"]) <= end]
    if not before or not after or not matched_hit(result.get("stimulus"), shooter):
        return {"status": "inconclusive", "reason": "Missing synchronized native observations around the hit"}
    base = before[-1]
    memory = [state for state in after if state["source"] == shooter
              and base["now"] <= state["hit"] <= state["now"] and state["hit"] > base["hit"]]
    selected = [state for state in memory if state["hit"] <= state["selected"] <= state["now"]
                and state["selected"] > base["selected"]]
    accepted = any(state["selected"] <= state["accepted"] <= state["now"]
                   and state["accepted"] > base["accepted"] for state in selected)
    if not accepted:
        return {"status": "selected-only" if selected else "not-exercised", "hitRemembered": bool(memory),
                "selected": bool(selected), "reason": "Controlled hit remembered without an accepted cover decision"
                if memory else "The filmed hit did not arm SAIN's incoming-fire memory"}
    motion = motion_summary(samples, victim, start, end)
    return {"status": "decision-observed", "hitRemembered": True, "accepted": True, "movement": motion,
            "reason": "SAIN accepted the cover decision for the filmed shooter. Pre-impact decision: "
                      + str(motion.get("decisionBefore"))}


def replay(directory):
    def read(name):
        with (directory / name).open(encoding="utf-8-sig") as source:
            return json.load(source)

    request, result = read("accepted.json"), read("result.json")
    setup = read("setup.json")
    verify_identity(result, setup, request)
    if result.get("reason") != "recorded" or not (result.get("stimulus") or "").startswith("ok "):
        return {"status": "inconclusive", "reason": "The trial did not complete its controlled stimulus"}
    role = read("p07.json") if result["scenario"] == "sain-p07" else None
    return evaluate(result, setup, role)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path, help="Directory holding one trial's JSON files")
    try:
        verdict = replay(parser.parse_args().directory)
    except (OSError, ValueError, KeyError, TypeError, IndexError) as error:
        print(f"Invalid trial evidence: {error}", file=sys.stderr)
        sys.exit(2)
    print(json.dumps(verdict, indent=2, allow_nan=False))
    sys.exit(0 if verdict["status"] in ("pass", "decision-observed") else 1)
