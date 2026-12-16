"""Audit native decision and search traces for a DEV Factory run; never infer a pass from setup alone."""
import argparse
from collections import defaultdict
import json
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from FeatureBatch.observations import Observation, ghost_handoffs, read
from silent_contact import natural_sound_walk


def audit(rows):
    by_pair = defaultdict(list)
    evidence = {key: [] for key in ("A01", "A02", "A03", "A12", "A13", "P02", "P08", "P09", "P10", "I02")}
    for row in rows:
        data = row.get("data") or {}
        if isinstance(data, dict) and row.get("id") and isinstance(data.get("target"), str) and data["target"]:
            by_pair[(row.get("episode"), row["id"], data["target"])].append(row)
    for (episode, actor, target), events in by_pair.items():
        events.sort(key=lambda r:r["t"])
        def match(kind, **conditions):
            return [r for r in events if r["kind"]==kind and all(r["data"].get(k)==v for k,v in conditions.items())]
        def store(key, reason, *chain):
            evidence[key].append(dict(actor=actor,target=target,episode=episode,reason=reason,
                                      times=[round(r["t"],3) for r in chain]))
        def ordered(key, reason, groups):
            picked=[]
            for group in groups:
                hit=next((r for r in group if not picked or r["t"] >= picked[-1]["t"]),None)
                if hit is None: return
                picked.append(hit)
            store(key,reason,*picked)
        def stages(feature,stage): return match("tactic-stage",feature=feature,stage=stage)
        candidates=match("tactic-candidate",visible=False)
        native_names={"Push":"RushEnemy","FallBack":"SeekCover","Search":"Search","Hold":"Freeze",
                      "Grenade":"ThrowGrenade","Flank":"ShiftCover","Shoot":"StandAndShoot","Cover":"SeekCover"}
        def verify_selected(feature,option):
            decision=native_names.get(option["data"].get("tactic"));t=option["t"]
            if not decision:return []
            accepted=next((r for r in stages(feature,"accepted") if r["data"].get("detail")==decision and t-.01<=r["t"]<=t+.1),None)
            if not accepted:return []
            started=next((r for r in stages(feature,"started") if r["data"].get("detail")==decision+"Action" and
                          accepted["t"]<=r["t"]<=accepted["t"]+2),None)
            return [accepted,started] if started else []
        for group in sorted({r["data"]["frame"] for r in candidates}):
            options=[r for r in candidates if r["data"]["frame"]==group]
            if any(r["data"]["result"]!="accepted" for r in options[:-1]) and options[-1]["data"]["result"]=="accepted":
                actual=verify_selected("A01",options[-1])
                if actual:
                    store("A01","hidden refusal then next available choice, matching native action",options[0],options[-1],*actual)
                    break
        for option in match("tactic-candidate",visible=True,result="accepted"):
            actual=verify_selected("A02",option)
            if actual:
                store("A02","personally visible choice and matching native action",option,*actual)
                break
        stimuli = match("tactic-stimulus")
        for start, end in zip(stimuli, stimuli[1:]):
            if start["data"].get("action") != "short-occlusion" or end["data"].get("action") != "reacquire":
                continue
            held = next((r for r in stages("A03","accepted") if start["t"] <= r["t"] < end["t"]), None)
            if not held: continue
            hidden = next((r for r in match("tactic-contact",visible=False,physicalLos=False)
                           if held["t"] <= r["t"] < end["t"] and r["data"].get("aimAge", 99) <= 1.5), None)
            next_stimulus = next((s["t"] for s in stimuli if s["t"] > end["t"]), float("inf"))
            seen = next((r for r in match("tactic-contact",visible=True) if end["t"] <= r["t"] < next_stimulus), None)
            if hidden and seen:
                store("A03","short physical occlusion, held action then actual reacquisition",start,held,hidden,end,seen)
                break
        progress=match("tactic-progress")
        moving=[r for r in progress if r["data"]["sample"].get("MovementSeconds",0)>0]
        paused=[r for r in progress if r["data"]["sample"].get("State")=="paused"]
        arrived=[r for r in progress if r["data"]["sample"].get("State")=="arrived"]
        if moving and paused and arrived: store("A12","observed motion, pause and arrival",moving[0],paused[0],arrived[0])
        ordered("A13","handoff, real native decision and next action started",[stages("A13","returned"),stages("A13","native-decision"),stages("A13","started")])
        gait=[r for r in match("tactic-search") if r["data"].get("stage") in ("quiet-engage","quiet-search") and
              0 < r["data"].get("speed",1)<1 and not r["data"].get("running") and r["data"].get("action")]
        if gait: store("P02","capped movement requested during an actual solo action",gait[0])
        silent=[r for r in match("tactic-contact",visible=False,observed=False,heard=True) if r["data"].get("contactAge",0)>=15]
        ordered("P08","heard-only cue elapsed, actual walking search",
                [match("tactic-stimulus",action="single-loot-cue"),silent,match("tactic-search",stage="silent-search",running=False)])
        natural = natural_sound_walk(events)
        if natural:
            store("P08","native sound mark reached on foot and opponent seen again",*natural)
            evidence["P08"][-1]["naturalSoundWalk"] = True
        visited=[r for r in match("tactic-contact",visible=False,visited=True) if r["data"].get("contactAge",0)>=19]
        ordered("P09","empty visited position followed by release",[visited,match("tactic-search",stage="search-check-position-empty")])
        for chain in ghost_handoffs(events):
            store("I02", "same bot returned from ORBIT sleep and began a new SAIN combat generation", *chain)
    sites={}
    for r in rows:
        d=r.get("data") or {}
        if r.get("kind")!="environment-site" or not isinstance(d,dict) or not d.get("target") or d.get("stableSeconds",0)<.6:
            continue
        actual=d.get("trace",{})
        key=d.get("site")
        expected={"indoor-roof":("Indoor","indoor","detected"),"outside-overhang":("Outdoor","outdoor","detected"),
                  "outside-clear":("Outdoor","outdoor","clear-to-limit")}.get(key)
        if expected is None or expected!=(d.get("mapEnvironment"),actual.get("Reported"),actual.get("Ceiling")) or d.get("geometry")!=expected[2]:
            continue
        if actual.get("EftIndoor")!=(expected[0]=="Indoor") or actual.get("Conflict") or expected[2]=="detected" and not d.get("collider"):
            continue
        sites.setdefault(key,dict(actor=r["id"], target=d["target"], episode=r.get("episode"), t=r["t"], source=r.get("source"),
                                  position=d.get("position"),site=key,collider=d.get("collider")))
    if set(sites)=={"indoor-roof","outside-overhang","outside-clear"}:
        evidence["P10"]=list(sites.values())
    from decision_contracts import assess
    contracts=assess(rows,evidence)
    features = {}
    for key, events in evidence.items():
        contract = contracts[key]
        status = "observed" if contract["complete"] else "partial" if events or any(contract["checks"].values()) else "not-demonstrated"
        features[key] = {"evidence":events, "result":status, "contract":contract}
    return {"features":features}


if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("run",type=Path)
    parser.add_argument("--output",type=Path)
    parser.add_argument("--p10-reference",type=Path,action="append",default=[],help="include only physical environment evidence from another raid")
    args=parser.parse_args()
    file=args.run/"lot35.jsonl" if args.run.is_dir() else args.run
    with file.open(encoding="utf-8-sig") as src:
        rows=[dict(json.loads(line),source=str(file.parent.name)) for line in src if line.strip()]
    if args.p10_reference:
        candidate = read(file.parent / "accepted.json")["sainSha256"]
        mvid = read(file.parent / "result.json")["sainMvid"]
        primary = Observation(file.parent, candidate, mvid)
        sessions = {primary.session}
        for ref in args.p10_reference:
            directory = ref if ref.is_dir() else ref.parent
            other = Observation(directory, candidate, mvid)
            if other.session in sessions:
                raise ValueError(f"Duplicate raid reference: {directory}")
            sessions.add(other.session)
            rows.extend(dict(row, source=directory.name) for row in other.of("environment-site"))
    result=audit(rows)
    text=json.dumps(result,indent=2,ensure_ascii=False)
    if args.output: args.output.write_text(text+"\n",encoding="utf-8")
    print(text)
