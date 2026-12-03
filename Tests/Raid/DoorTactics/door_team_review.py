"""Review the six door-team features across recorded DEV raids and identify missing game observations."""
import argparse
from collections import defaultdict
import gzip
import json
import math
from pathlib import Path

from door_observations import audit


REQUIRED = {
    "D07": {"selected-clear-and-physically-entered", "fake-holstered-and-entered", "own-blast-before-entry"},
    "D08": {"fresh"},  # The production DoorContactWindow suite covers the extended time boundary.
    "D10": {"selected-and-held-stay", "selected-and-held-reposition", "refused-unusable-frame"},
    "D11": {"simultaneous-posts-and-release"},
    "D12": {"third-party-target-then-resumed-door"},
    "D14": {"unique-owner-contention-and-release"},
}


def physical_clear_variants(rows, direct):
    """Start from an audited physical crossing. Never join actions from another bot, door or session."""
    for crossing in direct:
        if crossing["variant"] != "selected-clear-and-physically-entered":
            continue
        start, end = crossing["times"]
        events = sorted((r for r in rows if r.get("id") == crossing["actor"] and r.get("episode") == crossing["episode"]
                         and start <= round(r["t"], 3) <= end and isinstance(r.get("data"), dict)), key=lambda r: r["t"])
        actions = [r for r in events if r["kind"] == "door-action" and r["data"].get("door") == crossing["link"]
                   and r["data"].get("plan") == "Clear"]
        bodies = [r for r in events if r["kind"] == "door-body" and r["data"].get("activeDoor") == crossing["link"]
                  and r["data"].get("plan") == "Clear" and r["data"].get("nativeDecision") == "DoorTactic"]

        def action(name, after):
            return next((r["t"] for r in actions if r["t"] >= after and r["data"].get("action") == name), math.inf)

        def witness(variant, times):
            return dict(actor=crossing["actor"], episode=crossing["episode"], link=crossing["link"],
                        variant=variant, times=[round(t, 3) for t in (start, *times, end)])

        draw = action("step.ClearFakeDraw", -math.inf)
        hands = next((r["t"] for r in bodies if r["t"] >= draw and r["data"].get("grenade") is True
                      and r["data"].get("step") in ("ClearFakeDraw", "ClearFakeHolster")), math.inf)
        holster = action("step.ClearFakeHolster", draw)
        returned = action("door.clear.fake", max(holster, hands))
        recovered = next((r["t"] for r in bodies if r["t"] >= holster and r["t"] >= hands
                          and r["data"].get("ready") is True and not r["data"].get("grenade")), math.inf)
        dash = action("step.ClearDash", returned)
        if max(dash, recovered) <= end:
            yield witness("fake-holstered-and-entered", (draw, hands, holster, returned, recovered, dash))

        throw = action("step.ClearThrow", -math.inf)
        wait = action("step.ClearWait", throw)
        projectile = action("door.clear.projectileObserved", throw)
        blast = action("door.clear.explosionObserved", max(wait, projectile))
        dash = action("step.ClearDash", blast)
        if dash <= end:
            yield witness("own-blast-before-entry", (throw, wait, projectile, blast, dash))


def summarize(directories):
    proofs = {key: defaultdict(list) for key in REQUIRED}
    for directory in directories:
        result = json.loads((directory / "result.json").read_text(encoding="utf-8-sig"))
        raw = directory / "lot35.jsonl"
        stream = raw.open("rt", encoding="utf-8-sig") if raw.is_file() else gzip.open(
            directory / "lot35.jsonl.gz", "rt", encoding="utf-8-sig")
        with stream:
            rows = [json.loads(line) for line in stream if line.strip()]
        if not rows or rows[0]["kind"] != "raid" or rows[0]["data"].get("session") != result.get("session"):
            raise ValueError(f"Raid identity mismatch in {directory}")
        if (result.get("testTarget") != "sain-port" or result.get("profileId") != "6b0fd1c2e98f4606f4a332e6"
                or not result.get("sainMvid") or result["sainMvid"] != rows[0]["data"].get("mvid")
                or rows[0]["data"].get("provider") not in (None, "native")):
            raise ValueError(f"Expected a native SAIN raid in {directory}")
        excluded = {r["episode"] for r in rows if r["kind"] == "card-error"}
        valid = [r for r in rows if r["episode"] not in excluded]
        grades = audit(valid)["features"]
        extra = list(physical_clear_variants(valid, grades["D07"]["evidence"]))
        for key in REQUIRED:
            for entry in grades[key]["evidence"] + (extra if key == "D07" else []):
                proofs[key][entry["variant"]].append(dict(run=directory.name, **entry))
    return {key: dict(observed=dict(variants), missingInGame=sorted(REQUIRED[key] - variants.keys()))
            for key, variants in proofs.items()}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("raids", type=Path, nargs="+")
    parser.add_argument("--output", type=Path)
    options = parser.parse_args()
    report = summarize(options.raids)
    if options.output:
        options.output.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({key: value["missingInGame"] for key, value in report.items()}))
