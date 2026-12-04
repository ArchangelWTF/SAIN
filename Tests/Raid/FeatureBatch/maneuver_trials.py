"""Tie native signals to the two disposable raid actors and to observed movement."""
from collections import defaultdict
from bisect import bisect_right
from math import dist, hypot, isfinite

CODES = "L05 A14-CLIENT E04 M01 M02 M03 M04 M05 M06 M07 M08 M11 M12 M13 M14".split()

def ground_distance(a,b):
    return hypot(a[0]-b[0],a[2]-b[2])

def observations(rows):
    events = {k:[] for k in CODES}
    pairs = {r["episode"]:(r["id"],r["data"]["hostile"]) for r in rows if r["kind"]=="pair"}
    samples=defaultdict(list)
    placements=defaultdict(list)
    outdoor_steps=defaultdict(set)
    weave_legs={}
    pause_steps={}
    corner_origins={}
    corner_proved=set()
    peek_legs={}
    reached_legs={}
    measured_peeks=set()
    witnessed_losses={}
    for r in rows:
        if r["kind"] == "lot2-controlled-input" and r["data"].get("input") == "placed-at-native-initial-cover":
            placements[r["episode"],r["id"]].append(r["t"])
        elif r["kind"] == "lot2-place" and r["data"].get("target"):
            placements[r["episode"],r["data"]["target"]].append(r["t"])
        if r["kind"]=="bot":
            samples[r["episode"],r["id"]].append((r["t"],r["data"]))
    for r in rows:
        ep,bot,t,d = r["episode"],r["id"],r["t"],r.get("data") or {}
        pair=pairs.get(ep)
        if pair is None or bot not in pair: continue
        other=pair[1] if bot==pair[0] else pair[0]
        if bot==pair[0] and r["kind"]=="lot2-controlled-input" and d.get("input")=="witnessed-dev-squadmate-loss":
            if d.get("target")==other and d.get("victim") and d["victim"] not in pair:
                witnessed_losses[ep,bot,other]=d["victim"]
            continue
        if r["kind"]=="lot2-ally-loss":
            key=(ep,bot,other)
            if (key in witnessed_losses and d.get("victim")==witnessed_losses[key] and d.get("dead") is True
                    and d.get("goal")==d.get("target")==other and d.get("reason")=="last-squadmate-down"
                    and "LastAlly" in (d.get("rolled") or "").split(", ") and d.get("action")=="SeekCoverAction"):
                events["A14-CLIENT"].append(dict(actor=bot,episode=ep,time=t,phase="withdrew after witnessed loss",**d))
                del witnessed_losses[key]
            continue
        if r["kind"]=="lot2-corner-action" and bot==pair[0] and d.get("target")==other:
            code=None
            if (d.get("action")=="RushEnemyAction" and d.get("chaseTarget")==other
                    and d.get("chaseState")=="moving" and d.get("owned") is True and d.get("requests",0)>0):
                code,seq,phase="M05",d["chaseEpisode"],"moved on pursuit route"
            elif (d.get("action")=="FreezeAction" and d.get("holdTarget")==other and d.get("step") is True
                    and d.get("holdGoal") and d.get("destination") and dist(d["holdGoal"],d["destination"])<.4):
                code,seq,phase="M08",d["holdEpisode"],"moved to angle"
            if code:
                key=(ep,bot,other,code,seq,tuple(d["destination"]),bisect_right(placements[ep,bot],t),bisect_right(placements[ep,other],t))
                origin=corner_origins.setdefault(key,d["position"])
                progress=dist(origin,d["destination"])-dist(d["position"],d["destination"])
                if key not in corner_proved and progress>=.25 and d.get("seen") is True:
                    corner_proved.add(key)
                    events[code].append(dict(actor=bot,episode=ep,time=t,phase=phase,afterMovement=progress,**d))
            continue
        if r["kind"] == "lot2-weave" and d.get("target") == other and d.get("sprinting") is True and d.get("context"):
            key = (ep,bot,other,d["context"],bisect_right(placements[ep,bot],t))
            prior = weave_legs.get(key)
            if prior and 0 < t-prior[0] <= 1.5 and dist(prior[1]["goal"],d["goal"]) < .7:
                delta = ground_distance(prior[1]["position"],d["position"])
                if prior[1]["yaw"] * d["yaw"] < 0 and delta >= .6:
                    events["M11"].append(dict(actor=bot,episode=ep,time=t,phase="switched on same route",afterMovement=delta,**d))
            weave_legs[key] = (t,d)
            continue
        if r["kind"] == "lot2-outcome-scoring":
            if (bot == pair[0] and d.get("target") == other and d.get("controlledHistory") is True
                    and d.get("liveContact") is True and d.get("history") == 2
                    and d.get("noResult") == d.get("oneResult") == d.get("urgent") == 50
                    and d.get("twoResults") == 40 and d.get("health") == 1 and d.get("ammo",0) >= .25
                    and d.get("before") == d.get("urgentChoice") == "Push" and d.get("after") == "Hold"):
                events["E04"].append(dict(actor=bot,episode=ep,time=t,phase="controlled comparable outcomes",**d))
            continue
        if r["kind"] == "lot2-outdoor-contact":
            if bot != pair[0] or d.get("target") != other:
                continue
            segment = bisect_right(placements[ep,bot], t)
            for code, policy in (("M13","relocation"), ("M14","feint")):
                episode = d.get(policy + "Episode")
                if not episode or d.get(policy + "Target") != other:
                    continue
                steps = outdoor_steps[ep,bot,other,code,episode,segment]
                phase = None
                if code == "M13":
                    if d.get("relocation") == "moving" and (d.get("orders") or 0) > 0:
                        steps.add("ordered")
                    if ("ordered" in steps and d.get("arrived") is True and d.get("moved") is True
                            and (d.get("travel") or 0) >= .65 and d.get("holding") is True):
                        phase = "arrival and hold observed"
                else:
                    if d.get("leg") == "out" and d.get("feint") == "out":
                        steps.add("out")
                    if "out" in steps and d.get("leg") == "back" and d.get("feint") == "back":
                        steps.add("back")
                    # The action captures these two positions on the physical visibility transitions.
                    # They survive a complete sortie between two half-second fixture samples.
                    origin, outward, home = (d.get(k) for k in ("origin", "exposurePosition", "returnPosition"))
                    measured = (all(isinstance(p, list) and len(p)==3 and all(isfinite(v) for v in p)
                                    for p in (origin,outward,home)) and ground_distance(origin,outward)>.15
                                and ground_distance(origin,home)<.7 and d.get("returnAt",0)>d.get("exposureAt",0)>0)
                    if ((measured or "back" in steps) and (d.get("completedPeeks") or 0) > 0 and d.get("returned") is True
                            and d.get("feintMoved") is True and d.get("exposed") is True):
                        phase = "peek and return observed"
                if phase and phase not in steps:
                    steps.add(phase)
                    events[code].append(dict(actor=bot,episode=ep,time=t,phase=phase,**d))
            continue
        if r["kind"] == "lot2-exposure":
            if d.get("target")!=other or not d["ai"] or not all(isfinite(d[k]) for k in ("local","factor")) or d["factor"]<=0: continue
            code,phase="L05","gain-sight sample"
        elif r["kind"]=="lot2-maneuver" and d.get("feature") in events and d.get("target")==other:
            code,phase=d["feature"],d["phase"]
        elif r["kind"]=="tactic-stage" and d.get("feature")=="A14-CLIENT" and d.get("target")==other and d.get("stage")=="started":
            code,phase="A14-CLIENT",d["detail"]
        else: continue
        origin=d.get("position")
        next_placement = next((stamp for stamp in placements[ep,bot] if stamp >= t), float("inf"))
        after=[(ts,rec) for ts,rec in samples[ep,bot] if t<ts<=t+1.25 and ts<next_placement and rec.get("target")==other]
        displacement=round(max((dist(rec["position"],origin) for ts,rec in after),default=0),3) if origin else None
        if code=="M03" and d.get("parentStep") is not None and origin and phase in ("reached cover","reached firing opening"):
            key=(ep,bot,other,d["parentStep"],bisect_right(placements[ep,bot],t),bisect_right(placements[ep,other],t))
            legs=reached_legs.setdefault(key,[])
            legs.append((phase,origin))
            if len(legs)>3:
                legs.pop(0)
            if key not in measured_peeks and [name for name,_ in legs]==["reached cover","reached firing opening","reached cover"]:
                home,opening,back=(p for _,p in legs)
                out=ground_distance(home,opening)
                returned=ground_distance(opening,back)
                # The native arrival event checks distance and physical line of sight on each side.
                if min(out,returned)>=.2 and dist(home,back)<min(.5,out*.75):
                    measured_peeks.add(key)
                    events["M03"].append(dict(actor=bot,episode=ep,time=t,phase="returned to same cover",
                        target=other,parentStep=d["parentStep"],outbound=round(out,2),returned=round(returned,2)))
        if code=="M03" and d.get("parentStep") is not None and origin and phase in ("retreat","peek"):
            key=(ep,bot,other,d["parentStep"],bisect_right(placements[ep,bot],t),bisect_right(placements[ep,other],t))
            legs=peek_legs.setdefault(key,[])
            if not legs and phase=="retreat":
                legs.append(origin)
            elif len(legs)==1 and phase=="peek" and ground_distance(legs[0],origin)>=.55:
                legs.append(origin)
            elif key not in measured_peeks and len(legs)==2 and phase=="retreat" and ground_distance(legs[1],origin)>=.55 and dist(legs[0],origin)<.5:
                next_target_move=next((v for v in placements[ep,other] if v>=t),float("inf"))
                for ts,rec in after:
                    if ts<next_target_move and dist(rec["position"],legs[1])<.45 and ground_distance(rec["position"],origin)>=.55:
                        measured_peeks.add(key)
                        events["M03"].append(dict(actor=bot,episode=ep,time=ts,phase="returned to same cover",
                            target=other,parentStep=d["parentStep"],outbound=round(ground_distance(legs[1],origin),2),
                            returned=round(ground_distance(origin,rec["position"]),2)))
                        legs.append(rec["position"])
                        break
        if code in ("M01","M02") and d.get("parentStep") is not None:
            seq=(ep,bot,other,d["parentStep"],bisect_right(placements[ep,bot],t),bisect_right(placements[ep,other],t))
            if code=="M02" and phase=="stopped":
                pause_steps[seq]="stopped"
            # "stopped" is the request. Confirm the body's measured speed at the actual shot.
            elif (code=="M02" and phase=="shot" and pause_steps.get(seq)=="stopped"
                  and isinstance(d.get("speed"), (int, float)) and 0 <= d["speed"] <= .12):
                pause_steps[seq]="shot"
            elif code=="M01" and phase=="walk" and pause_steps.get(seq)=="shot" and origin:
                next_target_move=next((v for v in placements[ep,other] if v>=t),float("inf"))
                for ts,rec in after:
                    travel=ground_distance(rec["position"],origin)
                    if ts<next_target_move and travel>=.6:
                        pause_steps.pop(seq)
                        events["M02"].append(dict(actor=bot,target=other,parentStep=d["parentStep"],episode=ep,
                            time=ts,phase="resumed after shot",afterMovement=round(travel,3)))
                        break
        events[code].append(dict(actor=bot,episode=ep,time=t,phase=phase,afterMovement=displacement,**{k:v for k,v in d.items() if k not in ("feature","phase")}))
    return events
