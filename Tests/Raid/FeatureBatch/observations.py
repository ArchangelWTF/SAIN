"""Verify evidence from consecutive raids of the same native SAIN candidate."""
import json
import re
import uuid
from pathlib import Path
if __package__:
    from .card_lifecycle import execution_coverage, recoverable_cards
else:
    from card_lifecycle import execution_coverage, recoverable_cards


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def matching_map(accepted, result):
    maps = {
        "sain-lot35-factory": ("factory4_day",),
        "sain-lot35-environment": ("bigmap", "woods"),
        "sain-lot35-normal": ("factory4_day", "bigmap", "woods"),
    }
    return (accepted.get("scenario") == result.get("scenario")
            and accepted.get("map") == result.get("map")
            and result.get("map") in maps.get(result.get("scenario"), ()))


def ghost_handoffs(events):
    stages = (("seeking-combat", "combat", False, True),
              ("seeking-orbit", "orbit", False, False),
              ("seeking-sleep", "sleep", True, False),
              ("seeking-wake", "orbit", False, False),
              ("seeking-resumption", "combat", False, True))
    chains, partial = [], {}
    for row in events:
        if row.get("kind") != "handoff-observation":
            continue
        data = row["data"]
        key = (row["episode"], row["id"], data.get("target"))
        if not key[1] or not key[2] or type(data.get("generation")) != int:
            continue
        value = (data.get("stage"), data.get("owner"), data.get("asleep"), data.get("sees"))
        if value == stages[0]:
            partial[key] = [row]
            continue
        chain = partial.get(key)
        if not chain or value != stages[len(chain)] or row["t"] <= chain[-1]["t"]:
            continue
        # A generation begins only on entry into combat. Sleeping does not start a new one.
        expected = chain[0]["data"]["generation"] + (len(chain) == len(stages) - 1)
        if data["generation"] != expected:
            del partial[key]
            continue
        chain.append(row)
        if len(chain) == len(stages):
            chains.append(partial.pop(key))
    return chains


class Observation:
    def __init__(self, path, sha, mvid, allow_fixture_error=False):
        self.path = Path(path)
        accepted = read(self.path / "accepted.json")
        result = read(self.path / "result.json")
        self.reason = result.get("reason", "")
        self.finished = self.reason == "observed"
        env = read(self.path / "environment.json")
        if not re.fullmatch(r"[a-f0-9]{64}", sha):
            raise ValueError("Invalid candidate SHA-256")
        if (accepted["runId"] != self.path.name or not matching_map(accepted, result)
                or accepted.get("sainSha256") != sha or env["artifacts"]["SAIN"]["sha256"] != sha
                or result.get("testTarget") != "sain-port" or result.get("cometMvid") is not None
                or not (self.finished or (allow_fixture_error and (self.reason.startswith("error:") or self.reason == "raid changed")))
                or "COMET" in env["artifacts"] or not env.get("ok")):
            raise ValueError("Run, loaded mods or candidate identity mismatch")
        self.mvid = uuid.UUID(mvid)
        self.sha = sha
        self.session = uuid.UUID(result["session"])
        if self.mvid != uuid.UUID(result["sainMvid"]):
            raise ValueError("Candidate module identity mismatch")
        self.rows = [json.loads(line) for line in (self.path / "lot35.jsonl").read_text(
            encoding="utf-8-sig").splitlines() if line.strip()]
        if not self.rows or self.rows[0]["kind"] != "raid" or any(row["kind"] == "raid" for row in self.rows[1:]):
            raise ValueError("Missing world creation")
        self.raid = self.rows[0]["data"]
        if self.session != uuid.UUID(self.raid["session"]) or self.mvid != uuid.UUID(self.raid["mvid"]):
            raise ValueError("Mixed raid or module identities")
        if any(b["t"] < a["t"] for a, b in zip(self.rows, self.rows[1:])):
            raise ValueError("Out-of-order observations")
        cards = accepted.get("cards") or []
        self.excluded_episodes = []
        complete_rows, self.card_errors = recoverable_cards(self.rows, cards, self.finished)
        if self.reason == "raid changed":
            if (not cards or self.raid.get("natural") is not False or self.rows[0]["episode"] != 0
                    or not accepted.get("profileId") or accepted["profileId"] != result.get("profileId")
                    or accepted["profileId"] != env.get("profile_id") or env.get("profile_name") != "DEV"):
                raise ValueError("An interrupted world requires explicit cards on the authenticated DEV profile")
            coverage = execution_coverage(self.rows, cards, self.reason)
            completed = set(coverage["completed"])
            self.excluded_episodes = sorted({row["episode"] for row in self.rows if row["kind"] != "raid"} - completed)
            complete_rows = [row for row in complete_rows if row["kind"] == "raid" or row["episode"] in completed]
        self.rows = complete_rows
        self.returned = read(self.path / "return.json")
        self.started = self.raid["utc"]
        self.ended = result["endUtc"]

    def of(self, kind):
        return [r for r in self.rows if r["kind"] == kind]

    def runtime(self):
        scopes = self.of("scope")
        bodies = {r["id"] for r in self.of("bot") if r["data"].get("active") and r["data"].get("action")}
        return sorted({r["id"] for r in scopes if r["data"].get("ai") and r["data"].get("allowed")} & bodies)

    def native_provider(self):
        return self.raid.get("provider") == "native" and bool(self.runtime())

    def native_startup_receipt(self):
        report = self.raid.get("startupReceipt")
        if not (self.native_provider() and isinstance(report, dict) and report.get("Schema") == 1
                and report.get("Provider") == "native" and report.get("Step") == "complete"):
            return None
        try:
            if uuid.UUID(report["Module"]) != self.mvid or not uuid.UUID(report["Launch"]).int:
                return None
        except (ValueError, KeyError, TypeError, AttributeError):
            return None
        return report

    def deaths(self):
        releases = self.of("dead-body-released")
        return [r for r in self.of("native-death") if r.get("id") and r["data"].get("body")
                and r["data"].get("healthAlive") is False
                and any(s["id"] == r["id"] and s["data"].get("body") == r["data"]["body"]
                        and s["data"].get("world") == self.raid["world"] and r["t"] <= s["t"]
                        for s in releases)]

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
    if not first.finished or not second.finished or first.sha != second.sha or first.mvid != second.mvid or first.session == second.session:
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
