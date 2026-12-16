"""Physical passage across a surveyed native door, independently of reaching the action's goal."""
from collections import defaultdict
from math import hypot, dist


def audit_thresholds(rows, surveys=()):
    actors = defaultdict(list)
    for r in rows:
        if r.get("id") and isinstance(r.get("data"), dict):
            actors[r["episode"], r["id"]].append(r)
    frames = {}
    for source, survey in surveys:
        for item in survey.get("links", []):
            geom = item.get("geometry") or {}
            seg = geom.get("openSegment")
            if not seg or not item.get("usable"):
                continue
            a,b = seg["a"],seg["b"]
            x,z = b[0]-a[0], b[2]-a[2]
            width = hypot(x,z)
            if .4 <= width <= 4:
                # The segment's authored height may be above the floor.
                center = [(a[0]+b[0])/2,geom["panelCenter"][1],(a[2]+b[2])/2]
                frames.setdefault(item["id"], (center,[x/width,0,z/width],width/2,source))
    out = []
    for (episode, actor), events in actors.items():
        events.sort(key=lambda r:r["t"])
        current = {}
        for ev in events:
            data,t = ev["data"],ev["t"]
            door,phase = data.get("door"),data.get("phase")
            if ev["kind"]!="transit" or not door or not phase:
                continue
            if phase=="entry-selected":
                current[door]={"selected":t}
                continue
            run = current.get(door)
            if run is None:
                continue
            if phase=="entry-native-breach-observed":
                run["ownNativeAnimation"]=t
            elif phase=="entry-crossing" and "ownNativeAnimation" in run:
                run["weaponReady"]=t
            elif "weaponReady" in run and phase=="crossed":
                run["nativeTransitCrossed"]=t
            elif phase.startswith("entry-") and phase not in {"entry-reservation-released","entry-native-kick-requested"}:
                del current[door]
                if "weaponReady" not in run:
                    continue
                entry=[r["data"] for r in events if r["kind"]=="entry-geometry" and
                       r["data"].get("door")==door and run["selected"]<=r["t"]<=t+.03]
                frame=frames.get(door)
                if entry:
                    f=entry[0]
                    frame=(f["center"],f["axis"],f["halfWidth"],"this-attempt")
                if frame is None:
                    continue
                c,axis,half,source=frame
                def along(p):
                    return (p[0]-c[0])*axis[0]+(p[2]-c[2])*axis[2]
                def side(p):
                    return (p[0]-c[0])*(-axis[2])+(p[2]-c[2])*axis[0]
                samples=[(r["t"],r["data"]["position"]) for r in events if
                         r["kind"]=="bot" and run["selected"]-.55<=r["t"]<=t and r["data"].get("position")]
                if not samples or abs(side(samples[0][1]))<.15:
                    continue
                sign=-1 if side(samples[0][1])>0 else 1
                def measure(s):
                    return {"time": s[0], "signedMeters": round(sign*side(s[1]),4), "position": s[1]}
                for left,right in zip(samples,samples[1:]):
                    u,v=sign*side(left[1]),sign*side(right[1])
                    if not (u<0<v and 0<right[0]-left[0]<=.85 and right[0]>=run["weaponReady"]):
                        continue
                    frac=-u/(v-u)
                    gate=[a+(b-a)*frac for a,b in zip(left[1],right[1])]
                    if abs(along(gate))>half+.1 or abs(gate[1]-c[1])>1.2:
                        continue
                    tail=samples[-1]
                    out.append(dict(actor=actor,episode=episode,door=door,frameSource=source,**run,
                                    before=measure(left),after=measure(right),last=measure(tail),
                                    lastDistanceToExit=round(dist(tail[1],entry[0]["exit"]),4) if entry else None,
                                    terminal=phase,terminalAt=t))
                    break
    return out
