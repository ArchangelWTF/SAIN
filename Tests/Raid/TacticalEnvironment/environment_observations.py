"""Audit native Factory observations; a fixture command alone cannot establish a migrated behavior."""
from collections import defaultdict
import argparse
import json
from pathlib import Path
from math import isfinite


FEATURES = {
    "C02": ("normal", "frozen"),
    "C03": ("blocked-and-clear","true-threshold","partly-open","adjacent-leaf"),
    "C04": ("push-away", "unjam"),
    "C05": ("off", "occupied-sweep", "cleared-route"),
    "G02": ("engine-rejects", "engine-reuses", "friendly-nearby","corner-arc","open-door-arc"),
    "G04": ("own-object-reaction",),
}

def close_card(variant, grades):
    """Return all required observations for this door scenario once they are present."""
    if not variant:
        required = [(key, case) for key in ("C02", "C03", "C04", "C05") for case in FEATURES[key]]
    else:
        required = {
            "frozen": [("C02", "frozen")],
            "push-away": [("C04", "push-away")],
            "unjam": [("C04", "unjam")],
            "closing": [("C05", case) for case in FEATURES["C05"]],
        }.get(variant, [])
    if not all(case in grades[key]["observations"] for key, case in required):
        return []
    return [f"{key}:{case}" for key, case in required]


def audit(rows):
    results = {feature: {} for feature in FEATURES}
    groups = defaultdict(list)
    starts = defaultdict(list)
    for row in rows:
        if row.get("id") and isinstance(row.get("data"), dict):
            groups[row.get("episode"),row["id"]].append(row)
            data = row["data"]
            if row.get("kind") == "door-maintenance" and data.get("phase") in {"started","requested"}:
                starts[row.get("episode"),data.get("door")].append(row)

    for (episode, actor), events in groups.items():
        events.sort(key=lambda r:r["t"])

        def matches(category, **fields):
            return [r for r in events if r.get("kind")==category and
                    all(r["data"].get(k)==v for k,v in fields.items())]

        def store(feature, case, evidence):
            if case not in results[feature]:
                results[feature][case] = {"episode":episode,"actor":actor,"evidence":[
                    {"t":r["t"], "kind":r["kind"], "data":r["data"]} for r in evidence]}

        def chain(*lists):
            output = []
            for items in lists:
                chosen = next((r for r in items if not output or r["t"] >= output[-1]["t"]),None)
                if chosen is None:
                    return []
                output.append(chosen)
            return output

        for r in matches("door-panel-probe",insideAllowed=False,clearAllowed=True):
            d=r["data"]
            if d.get("door") and d.get("collider") and distinct_positions(d.get("inside"), d.get("clear")):
                store("C03","blocked-and-clear",[r])
        for r in matches("env-panel-case",thresholdAllowed=True,panelBlocked=True):
            d=r["data"]
            if d.get("collider") and d.get("door") and d.get("width",0)>.4 and distinct_positions(d.get("threshold"),d.get("panel")):
                store("C03","true-threshold",[r])
                if d.get("kind")=="angled-threshold" and d.get("intermediate") and d.get("turn",0)>10:
                    store("C03","partly-open",[r])
        for r in matches("env-panel-case",kind="neighbor",blocked=True):
            d=r["data"]
            if (d.get("door") and d.get("neighbor") and d["neighbor"]!=d["door"] and d.get("collider") and
                d.get("neighborCollider") and d["neighborCollider"]!=d["collider"] and d.get("sourceSeparation",0)>=1
                and 0<=d.get("neighborSeparation",1)<=.12):
                store("C03","adjacent-leaf",[r])

        doorids={e["data"]["door"] for e in events if e["data"].get("door")}
        for d in doorids:
            def phase(f,p):
                return matches("door-maintenance",feature=f,door=d,phase=p)

            def setup(kind):
                return matches("env-input",type=kind,door=d)

            def stable(r):
                data=r["data"]
                angle = data.get("angle")
                return isinstance(angle,(float,int)) and data.get("native") in ("Open","Shut")

            r=chain(phase("C02","started"),[r for r in phase("C02","native-completed") if stable(r)])
            if r: store("C02","normal",r)
            # Other Factory cards also sample the real leaf while its normal watchdog runs.
            if "normal" not in results["C02"]:
                evidence = normal_transition(matches("maintenance",feature="C02",door=d), matches("door-body",door=d))
                if evidence: store("C02","normal",evidence)
            r=chain(setup("freeze-current-interpolation"),phase("C02","correction-requested"),
                    [r for r in phase("C02","confirmed-recovery") if stable(r)])
            if r and r[0]["data"].get("target")==r[-1]["data"]["native"]:
                store("C02","frozen",r)
            for key,source in (("push-away","push-away"),("unjam","unjam")):
                for start in phase("C04",source+"-requested"):
                    a=start["data"].get("angle")
                    sign= -1 if key=="push-away" else 1
                    ok=[]
                    for r in phase("C04",source+"-confirmed"):
                        end=r["data"]; b=end.get("angle"); shut=end.get("shut"); op=end.get("open")
                        if all(isinstance(v,(float,int)) for v in (a,b,shut,op)) and abs(b-a)>10 and (b-shut)*(op-shut)*sign>0:
                            ok.append(r)
                    r=chain([start],ok)
                    if r: store("C04",key,r)
            r=chain([e for e in setup("close-default") if e["data"].get("enabled") is False],phase("C05","disabled"))
            if r: store("C05","off",r)
            r=chain(setup("occupy-sweep"),phase("C05","sweep-occupied"),setup("vacate-sweep"),phase("C05","clear-to-close"))
            if r: store("C05","occupied-sweep",r)
            r=chain(setup("enable-close"),phase("C05","clear-to-close"),phase("C05","requested"),
                    [r for r in phase("C05","confirmed-shut") if r["data"].get("native")=="Shut"])
            if not r:
                for request in phase("C05","requested"):
                    start=chain(setup("enable-close"),phase("C05","clear-to-close"),[request])
                    if start:
                        transition=sampled_closure(request,matches("env-door",door=d),starts[episode,d])
                        if transition:
                            r=sorted(start+transition,key=lambda e:e["t"])
                            break
            if r: store("C05","cleared-route",r)

        targets={r["data"]["target"] for r in events if r.get("kind") in ("engine-arc","engine-arc-result") and r["data"].get("target")}
        for target in targets:
            blocked=[r for r in matches("engine-arc-result",target=target,accepted=False)
                     if r["data"].get("blocker") and r["data"].get("contact")==r["data"]["blocker"]]
            r=chain(matches("env-input",type="block-arc",target=target),blocked)
            if r: store("G02","engine-rejects",r)
            for setup in matches("env-input",type="friendly-nearby",sameGroup=True,target=target):
                mate=setup["data"].get("ally")
                if not mate or mate==actor: continue
                guarded=[r for r in matches("engine-arc",target=target,phase="friendly-near-target",ally=mate)
                         if isinstance(r["data"].get("friendlyDistance"),(int,float)) and r["data"]["friendlyDistance"]<8]
                pair=chain([setup],guarded)
                if pair: store("G02","friendly-nearby",pair)
            for result in matches("engine-arc-result",target=target,accepted=True):
                d=result["data"]
                if d.get("aimSource")=="corner" and d.get("force",0)>0:
                    store("G02","corner-arc",[result])
                if d.get("aimSource")=="door" and d.get("door") and d.get("doorState")=="Open" and d.get("force",0)>0:
                    store("G02","open-door-arc",[result])
            for p in matches("engine-arc",target=target,phase="prepared",valid=True):
                item=p["data"].get("item")
                if not item or not p["data"].get("arc") or p["data"].get("angle") is None or not vector(p["data"].get("arcTarget")): continue
                thrown=[r for r in matches("engine-arc",target=target,phase="thrown",valid=True)
                        if r["data"].get("arc") and r["data"]["arc"]!=p["data"]["arc"] and
                        (not r["data"].get("item") or r["data"]["item"]==item)
                        and r["data"].get("arcTarget")==p["data"].get("arcTarget")
                        and r["data"].get("angle")==p["data"].get("angle")]
                r=chain([p],thrown,matches("engine-projectile",owner=actor,phase="spawned",item=item))
                if r and r[2]["t"]-r[1]["t"]<=8 and not any(r[1]["t"]<=s["t"]<=r[2]["t"] for s in matches("env-input",type="native-own-projectile-control")):
                    store("G02","engine-reuses",r)

        for birth in matches("engine-projectile",owner=actor,phase="spawned"):
            projectile=birth["data"].get("projectile")
            if not isinstance(projectile,int): continue
            origin=matches("projectile",projectile=projectile,phase="tracking")
            reaction=matches("own-projectile-reaction",projectile=projectile,owner=actor,reaction="Scatter")
            physical=matches("engine-projectile",projectile=projectile,owner=actor,phase="exploded")
            retired=[r for r in matches("projectile",projectile=projectile) if r["data"].get("phase") in ("exploded","destroyed","expired")]
            if not origin or not physical or not retired: continue
            # Engine and mod share a synchronous dispatcher. Either callback may be invoked first.
            r=chain([birth],reaction,physical)
            if r and abs(origin[0]["t"]-birth["t"])<.2 and retired[-1]["t"]>=r[1]["t"]:
                store("G04","own-object-reaction",[birth,origin[0],r[1],physical[0],retired[-1]])

    return {"features":{f:{"result":"observed" if all(k in results[f] for k in required) else
                           "partial" if results[f] else "not-demonstrated","observations":results[f],
                           "missing":[k for k in required if k not in results[f]]} for f,required in FEATURES.items()}}


def sampled_closure(request, samples, starts):
    """The path watcher can retire before EFT finishes animating the very same door."""
    data = request["data"]
    def finite_angle(value):
        return type(value) in (float,int) and isfinite(value)
    if data.get("native") != "Interacting" or not all(finite_angle(data.get(k)) for k in ("angle","open","shut")):
        return []
    def distance(angle, target):
        return abs((angle-target+180) % 360-180)
    span=distance(data["open"],data["shut"])
    if span<10 or distance(data["angle"],data["open"])>.5:
        return []
    before=next((r for r in reversed(samples) if 0<=request["t"]-r["t"]<=1 and r["data"].get("native")=="Open"
                 and finite_angle(r["data"].get("angle")) and distance(r["data"]["angle"],data["open"])<=.5),None)
    if not before:
        return []
    last_t, last_gap = request["t"], span
    moving = settled = None
    for r in samples:
        if r["t"]<=request["t"]:
            continue
        if r["t"]-request["t"]>8 or r["t"]-last_t>1:
            break
        angle, state = r["data"].get("angle"),r["data"].get("native")
        if not finite_angle(angle) or r["data"].get("closing") is not True:
            break
        gap=distance(angle,data["shut"])
        if gap>last_gap+.5:
            break
        if state=="Interacting" and not settled:
            if .5<gap<span-.5:
                moving=r
        elif state=="Shut" and gap<=.5 and moving:
            if settled and r["t"]>settled["t"]:
                if any(request["t"]<other["t"]<=r["t"] or
                       other["t"]==request["t"] and other["id"]!=request["id"] for other in starts):
                    return []
                return [before,moving,settled,r]
            settled=r
        else:
            break
        last_t,last_gap=r["t"],gap
    return []


def normal_transition(notifications, bodies):
    """Same actor, episode and door are selected by the caller. Require one full native swing."""
    for start in notifications:
        if start["data"].get("phase") != "started":
            continue
        begin = start["t"]
        before = next((r for r in reversed(bodies) if 0 <= begin-r["t"] < 1 and
                       r["data"].get("nativeState") in ("Shut","Open")), None)
        if before is None or not isinstance(before["data"].get("link"), int):
            continue
        for end in notifications:
            if end["data"].get("phase") != "native-completed" or not 0 < end["t"]-begin <= 6:
                continue
            if any(begin < r["t"] <= end["t"] and r["data"].get("phase") not in
                   ("observed-local","native-completed") for r in notifications):
                continue
            link = before["data"]["link"]
            moving = next((r for r in bodies if begin <= r["t"] < end["t"] and
                           r["data"].get("link")==link and r["data"].get("nativeState")=="Interacting"), None)
            expected = "Open" if before["data"]["nativeState"]=="Shut" else "Shut"
            after = next((r for r in bodies if 0 <= r["t"]-end["t"] <= .75 and
                          r["data"].get("link")==link and r["data"].get("nativeState")==expected), None)
            if moving and after:
                return [before,start,moving,end,after]
    return []


def vector(value):
    return isinstance(value,(tuple,list)) and len(value)==3 and all(isinstance(n,(float,int)) and isfinite(n) for n in value)


def distinct_positions(first,second):
    return vector(first) and vector(second) and first!=second


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("run",type=Path)
    parser.add_argument("--output",type=Path)
    args=parser.parse_args()
    file=args.run/"lot35.jsonl" if args.run.is_dir() else args.run
    with file.open(encoding="utf-8-sig") as src:
        result=audit([json.loads(line) for line in src if line.strip()])
    text=json.dumps(result,indent=2,ensure_ascii=False)
    if args.output: args.output.write_text(text+"\n",encoding="utf-8")
    print(text)


if __name__=="__main__":
    main()
