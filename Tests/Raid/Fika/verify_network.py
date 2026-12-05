"""Verify remote state using the separate host and observer logs from a Factory DEV raid."""
from datetime import datetime
import json
import math
from pathlib import Path


def load(folder, role):
    rows = []
    for line in (folder/(role + ".jsonl")).read_text(encoding="utf-8-sig").splitlines():
        event = json.loads(line)
        if event["kind"] == "boot":
            rows = []
        rows.append((datetime.fromisoformat(event["utc"].replace("Z","+00:00")).timestamp(),
                     event["kind"],event["data"]))
    return rows


def window(rows, kind, low, high, subject):
    return [(t,d) for t,k,d in rows if k==kind and low<=t<=high and d["id"]==subject]


def verdicts(folder, event_window=None):
    host,observer=(load(folder,role) for role in ("Headless","Observer"))
    def groups(rows, authority):
        return {d["group"] for t,k,d in rows if k=="status" and d.get("world","")
                and d["world"].lower()=="factory4_day" and d["group"] and d["server"]==authority}
    shared=groups(host,True)&groups(observer,False)
    if len(shared)!=1:
        raise ValueError("A common Factory session and distinct host/client roles are required")
    results={}
    for t,k,d in host:
        if event_window and not event_window[0] <= t <= event_window[1]:
            continue
        if k=="published-door":
            feature={"reverse":"C04","recovery":"C02"}[d["scenario"]]
            angle=d["angle"]
            subject=d["id"]
            before=window(observer,"door",t-3,t-.2,subject)
            received=window(observer,"received-door",t-.2,t+3,subject)
            after=window(observer,"door",t-.1,t+4,subject)
            receipts=[(rt,p) for rt,p in received if p.get("applied") and abs(p["angle"]-angle)<=.5]
            stable=[(at,p) for at,p in after if receipts and at>=receipts[0][0] and p["state"]==d["state"] and abs(p["angle"]-angle)<=.5]
            valid=bool(before and abs(before[-1][1]["angle"]-angle)>15 and receipts and len(stable)>=2 and stable[-1][0]-stable[0][0]>.25)
            result=dict(verified=valid,id=subject,hostUTC=t,beforeAngle=before[-1][1]["angle"] if before else None,
                        targetAngle=angle,matchedSamples=len(stable),remoteDelayMs=round((receipts[0][0]-t)*1000) if receipts else None)
            if not results.get(feature,{}).get("verified"):
                results[feature]=result
        if k=="relocated":
            subject=d["id"]
            before=window(observer,"body",t-2,t-0.000001,subject)
            after=window(observer,"body",t,t+2,subject)
            moved=math.dist(d["from"],d["goal"])
            pos=lambda pair: pair[1]["pos"]
            old=next((x for x in reversed(before) if math.dist(pos(x),d["from"])<=.65 and math.dist(pos(x),d["goal"])>=.85),None)
            new=next((x for x in after if math.dist(pos(x),d["goal"])<=.5 and x[1].get("alive") is True
                      and old and math.dist(pos(x),pos(old))>.8),None)
            valid=bool(old and new and moved>=1.1 and math.dist(d["actual"],d["goal"])<=.25 and new[0]-old[0]<=1.5)
            result=dict(verified=valid,id=subject,hostUTC=t,hostDistance=moved,fromPosition=d["from"],expected=d["goal"],
                        observerBefore=pos(old) if old else None,observerAfter=pos(new) if new else None)
            if not results.get("C06",{}).get("verified"):
                results["C06"]=result
    results["C09"]=dict(verified=False,controllers=[d for t,k,d in host if k=="bot-controller"],
                        reason="Native Fika revival handles the local human player. No bot revival was observed.")
    return dict(group=shared.pop(),features=results)


if __name__=="__main__":
    import sys
    print(json.dumps(verdicts(Path(sys.argv[1])),indent=2))
