import argparse
import json
from pathlib import Path

parser = argparse.ArgumentParser()
parser.add_argument("role", choices=["Headless", "Observer", "Both"])
parser.add_argument("command")
args = parser.parse_args()
lab = Path("C:/Games/SPT-Fika-DEV")
if json.loads((lab/"dev-lab.json").read_text())["port"] != 6979:
    raise SystemExit("Unexpected backend")
session = lab/"session"
for role in (["Observer", "Headless"] if args.role == "Both" else [args.role]):
    number = 1 + max((int(p.stem.split("-")[1]) for p in session.glob(role+"-*.txt")), default=0)
    target = session/f"{role}-{number}.txt"
    temp = target.with_suffix(".tmp")
    temp.write_text(args.command, encoding="utf-8")
    temp.rename(target)
    print(role, number, args.command)
