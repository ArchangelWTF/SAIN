"""Verify evidence from consecutive raids of the same native SAIN candidate."""
import json
import re
import uuid
from pathlib import Path


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


class Observation:
    def __init__(self, path, sha, mvid):
        self.path = Path(path)
        accepted = read(self.path / "accepted.json")
        result = read(self.path / "result.json")
        env = read(self.path / "environment.json")
        if not re.fullmatch(r"[a-f0-9]{64}", sha):
            raise ValueError("Invalid candidate SHA-256")
        if (accepted["runId"] != self.path.name or accepted.get("scenario") != result.get("scenario")
                or accepted.get("sainSha256") != sha or env["artifacts"]["SAIN"]["sha256"] != sha
                or result.get("testTarget") != "sain-port" or result.get("cometMvid") is not None
                or result.get("map") != "factory4_day" or result.get("reason") != "observed"
                or "COMET" in env["artifacts"] or not env.get("ok")):
            raise ValueError("Run, loaded mods or candidate identity mismatch")
        self.mvid = uuid.UUID(mvid)
        self.sha = sha
        self.session = uuid.UUID(result["session"])
        if self.mvid != uuid.UUID(result["sainMvid"]):
            raise ValueError("Candidate module identity mismatch")
        self.rows = [json.loads(line) for line in (self.path / "lot35.jsonl").read_text(
            encoding="utf-8-sig").splitlines() if line.strip()]
        if not self.rows or self.rows[0]["kind"] != "raid":
            raise ValueError("Missing world creation")
        self.raid = self.rows[0]["data"]
        if self.session != uuid.UUID(self.raid["session"]) or self.mvid != uuid.UUID(self.raid["mvid"]):
            raise ValueError("Mixed raid or module identities")
        if any(b["t"] < a["t"] for a, b in zip(self.rows, self.rows[1:])):
            raise ValueError("Out-of-order observations")
        self.returned = read(self.path / "return.json")
        self.started = self.raid["utc"]
        self.ended = result["endUtc"]

    def of(self, kind):
        return [r for r in self.rows if r["kind"] == kind]

    def runtime(self):
        scopes = self.of("scope")
        bodies = {r["id"] for r in self.of("bot") if r["data"].get("active") and r["data"].get("action")}
        return sorted({r["id"] for r in scopes if r["data"].get("ai") and r["data"].get("allowed")} & bodies)

    def panels(self):
        return [r["data"] for r in self.of("door-panel-probe")
                if r["id"] and r["data"].get("collider") and r["data"].get("door")
                and r["data"].get("insideAllowed") is False and r["data"].get("clearAllowed") is True
                and r["data"].get("inside") != r["data"].get("clear")]

    def owners(self):
        by_bot = {}
        handoffs = []
        for r in self.of("owner"):
            bot, value = r["id"], r["data"]
            trail = by_bot.setdefault(bot, [])
            if not trail or value["owner"] != trail[-1]["owner"]:
                trail.append(value)
            if len(trail) >= 3:
                before, during, after = trail[-3:]
                if (before["owner"] == after["owner"] == "combat" and during["owner"] in
                        ("orbit", "sleep", "looting", "questing", "other", "extraction")
                        and before["generation"] == during["generation"]
                        and before["generation"] + 1 == after["generation"]):
                    handoffs.append((bot, during["owner"], after["generation"]))
        return handoffs


def consecutive_cleanup(first, second):
    if first.sha != second.sha or first.mvid != second.mvid or first.session == second.session:
        return False
    for key in ("world", "sainWorld", "manager"):
        if not first.raid.get(key) or not second.raid.get(key) or first.raid[key] == second.raid[key]:
            return False
    for observation in (first, second):
        returned = observation.returned
        if (returned.get("status") != "menu" or not {"sainWorld", "manager", "bots"} <= returned.keys()
                or any(returned[key] is not None for key in ("sainWorld", "manager", "bots"))):
            return False
    return bool(first.runtime() and second.runtime()
                and first.ended <= first.returned["utc"] <= second.started <= second.ended)
