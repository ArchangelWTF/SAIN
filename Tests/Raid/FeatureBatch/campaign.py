"""Combine independent, already witnessed cases on the same installed game build."""
from collections import defaultdict


def adjacent_in_suite(suite, first, second):
    """Only a driver-owned session establishes continuity of the game process."""
    if suite.get("testTarget") != "sain-port" or suite.get("sainSha256") != first.sha:
        return False
    records = suite.get("runs", [])
    for left, right in zip(records, records[1:]):
        if (left.get("run") == first.path.name and right.get("run") == second.path.name
                and left.get("session") == first.session.hex and right.get("session") == second.session.hex
                and left.get("return", {}).get("status") == right.get("return", {}).get("status") == "menu"):
            return True
    return False


def _cases(feature, grade):
    """Return required cases and their witnesses, without joining raw events across worlds."""
    if "contract" in grade:
        checks = grade["contract"]["checks"]
        required, present = set(checks), {k for k, v in checks.items() if v}
        if feature in ("A03", "A12", "P02", "P08"):
            required.add("same-pair-sequence")
            if grade["contract"]["complete"]:
                present.add("same-pair-sequence")
        return required, present
    if "observations" in grade:
        present = set(grade["observations"])
        return present | set(grade["missing"]), present
    if "missingVariants" in grade:
        present = {row["variant"] for row in grade["evidence"]}
        required = present | set(grade["missingVariants"])
        if feature == "D15":
            # Older saved verdicts predate the occupied-lane card.
            required.add("blocked-and-restored")
        if feature == "D01":
            required.update(("reached-frame-side", "declined-unusable-frame", "declined-claimed-door"))
        return required, present
    if feature == "I03":
        present = {k for k, v in grade["evidence"].items() if v}
        return present | set(grade["missing"]), present
    if feature == "C09":
        return {"native-death-and-release"}, {"native-death-and-release"} if grade.get("deadBodiesReleased") else set()
    return {"observed"}, {"observed"} if grade["result"] == "observed" else set()


def summarize(verdicts, clean_transitions):
    """Each verdict is a verified run. Cleanup needs the independent two-world check."""
    if not verdicts or len({(v["candidate"], v["sainMvid"]) for v in verdicts}) != 1:
        raise ValueError("A campaign needs one verified candidate and module")
    runs = [v["run"] for v in verdicts]
    if len(set(runs)) != len(runs) or len(clean_transitions) != len(runs) - 1:
        raise ValueError("Invalid raid sequence")
    required = defaultdict(set)
    witnessed = defaultdict(lambda: defaultdict(list))
    partial = set()
    for v in verdicts:
        if v["features"].keys() != verdicts[0]["features"].keys():
            raise ValueError("Inconsistent feature inventory")
        for feature, grade in v["features"].items():
            if grade["result"] != "not-demonstrated":
                partial.add(feature)
            cases, present = _cases(feature, grade)
            required[feature].update(cases)
            for case in sorted(present):
                witnessed[feature][case].append(v["run"])
    if "C13" in required:
        required["C13"] = {"two-successive-worlds"}
        witnessed["C13"].clear()
        for i, clean in enumerate(clean_transitions):
            if clean:
                witnessed["C13"]["two-successive-worlds"].append([runs[i], runs[i + 1]])
    result = {}
    for key in sorted(required):
        hits = witnessed[key]
        missing = sorted(required[key] - hits.keys())
        complete = bool(hits) and not missing
        grade = "observed" if complete else "partial" if hits or key in partial else "not-demonstrated"
        result[key] = {"solo": grade, "missing": missing, "observedIn": dict(hits)}
        if key in ("C02", "C04", "C09"):
            result[key]["fika"] = "deferred"
    return {"candidate": verdicts[0]["candidate"], "sainMvid": verdicts[0]["sainMvid"],
            "runs": [{"run": v["run"], "finished": v["completed"]} for v in verdicts], "features": result}
