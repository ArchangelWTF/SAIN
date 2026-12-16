import json
import subprocess
import sys
import time
from pathlib import Path

folder = Path("C:/Games/SPT-Fika-DEV/session")


def command(role, op):
    subprocess.run([sys.executable, str(Path(__file__).with_name("command.py")), role, op], check=True)


def records(role):
    path = folder / (role + ".jsonl")
    if not path.exists():
        return []
    rows = []
    for line in path.read_text(encoding="utf-8-sig").splitlines():
        try:
            row = json.loads(line)
        except ValueError:
            continue
        if row["kind"] == "boot":
            rows = []
        rows.append(row)
    if not rows or rows[0]["data"]["pid"] != int((folder.parent/(role+".pid")).read_text(encoding="utf-8-sig")):
        return []
    return rows


def last(rows, kind):
    return next((r["data"] for r in reversed(rows) if r["kind"] == kind), {})


if __name__ == "__main__":
    for attempt in range(24):
        command("Both", "status")
        time.sleep(4)
        observer = records("Observer")
        headless = records("Headless")
        obs = last(observer, "status") or {}
        head = last(headless, "status") or {}
        print("menu", obs.get("menu"), head.get("menu"), "transport", obs.get("doorReady"), head.get("doorReady"),flush=True)
        if last(observer, "requested") or last(observer, "joined"):
            break
        if obs.get("menu") and obs.get("profile") == "DEV" and head.get("profile") and head.get("doorReady") is not None:
            module = last(observer, "transport").get("module")
            if not module or module != last(headless, "transport").get("module"):
                raise SystemExit("Both peers must use the same embedded SAIN transport")
            print("Embedded transport", module, flush=True)
            command("Observer", "start")
            time.sleep(4)
            obs_rows = records("Observer")
            if last(obs_rows, "requested"):
                print("Lobby requested", flush=True)
                break
            print(last(obs_rows, "start-error"), flush=True)
        time.sleep(3)
    else:
        raise SystemExit("DEV menu or Fika lobby unavailable")
