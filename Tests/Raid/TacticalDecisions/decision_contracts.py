"""Contract-level observations for the native lot, independently from setup requests."""
from collections import defaultdict
from math import dist, isfinite


def walked_to_mark(samples, start, end):
    """Use body samples and a stable native sound mark to distinguish a walk from a teleport."""
    origin = previous = None
    for row in samples:
        if not start <= row["t"] <= end:
            continue
        data = row["data"]
        position, mark = data.get("position"), data.get("mark")
        if any(not isinstance(point, (list, tuple)) or len(point) != 3 or
               not all(isinstance(value, (int, float)) and isfinite(value) for value in point)
               for point in (position, mark)):
            previous = origin = None
            continue
        if previous is None or dist(mark, previous[1]) > .5 or dist(position, previous[0]) > 2.5:
            origin = None if data.get("visited") else (row, dist(position, mark))
        previous = position, mark
        if origin and data.get("visited") and origin[1] - dist(position, mark) >= 1:
            return [origin[0], row]
    return []


def assess(rows,evidence):
    keys=("A01","A02","A03","A12","A13","P02","P08","P09","P10","I02")
    checks={k:{} for k in keys}
    stage_names={
        "A01":("refusal_then_native_start",),
        "A02":("native_started","different_near_and_distant_cover_choices"),
        "A03":("short_occlusion_then_reacquisition","ended_after_long_occlusion"),
        "A12":("physical_progress","paused_on_known_activity","actual_arrival"),
        "A13":("request_yield_and_correct_native_start","native_animation_kept_ownership"),
        "P02":("quiet_locomotion","native_gait_restored"),
        "P08":("heard_only_after_delay","walked_to_sound_then_reacquired"),
        "P09":("visited_empty_contact_released","unstarted_search_released","fresh_evidence_reacquired"),
        "P10":("indoor_roof","outdoor_overhang","outdoor_sky"),
        "I02":("same_actor_all_five_real_owners",)
    }
    for k,names in stage_names.items(): checks[k]={s:[] for s in names}
    def add(k,name,actors,*events):
        checks[k][name].append({"episode":actors[0],"actor":actors[1],"target":actors[2],
                                "times":[round(e["t"],3) for e in events]})
    pairs=defaultdict(list)
    for r in rows:
        d=r.get("data") or {}
        if r.get("id") and isinstance(d,dict) and isinstance(d.get("target"),str) and d["target"]:
            pairs[(r.get("episode"),r["id"],d["target"])].append(r)
    near=[];far=[]
    for actors,logs in pairs.items():
        logs.sort(key=lambda r:r["t"])
        def select(kind,**terms):
            return [r for r in logs if r["kind"]==kind and all(r["data"].get(k)==v for k,v in terms.items())]
        def chain(*groups):
            found=[]
            for g in groups:
                hit=next((x for x in g if not found or x["t"]>=found[-1]["t"]),None)
                if hit is None:return []
                found.append(hit)
            return found
        def stage(feature,what):
            return select("tactic-stage",feature=feature,stage=what)
        def stimulus(what):
            return select("tactic-stimulus",action=what)
        def mark(k,name,*groups):
            c=chain(*groups)
            if c:add(k,name,actors,*c)
        visible=select("tactic-contact",visible=True)
        for k,name in (("A01","refusal_then_native_start"),("A02","native_started"),("A03","short_occlusion_then_reacquisition"),
                       ("P02","quiet_locomotion"),("P08","heard_only_after_delay"),("P09","visited_empty_contact_released"),
                       ("I02","same_actor_all_five_real_owners")):
            for ev in evidence[k]:
                if (ev["episode"],ev["actor"],ev["target"])==actors: checks[k][name].append(ev)
        for row in select("visible-cover-choice"):
            d=row["data"]
            action={"Shoot":"StandAndShoot","Cover":"SeekCover","Push":"RushEnemy"}.get(d.get("tactic"))
            if not action:continue
            starts=stage("A02","started")
            started=any(action.lower() in r["data"].get("detail","").replace(" ","").lower() and row["t"]<=r["t"]<row["t"]+5 for r in starts)
            if not started and not(action in (d.get("actual") or "") and action==d.get("native")):continue
            if d["coverDistance"]<=4.0:near.append((actors,row))
            if d["coverDistance"]>12.0:far.append((actors,row))
        # Losing sight for more than both configured continuity durations must give back the original angle.
        starts=stimulus("long-occlusion")
        for start in starts:
            after=[r for r in select("tactic-contact",visible=False,physicalLos=False) if r["t"]>=start["t"] and r["data"].get("aimAge",0)>1.51]
            changes=[r for r in select("tactic-stage") if r["t"]>=start["t"] and r["data"].get("stage") in ("requested","returned")
                     and r["data"].get("feature")!="A03"]
            # A native decision may be emitted immediately on expiry, in between periodic observations.
            hits=chain([start],after,changes) or chain([start],changes,after)
            if hits and any(r["t"]>after[0]["t"] and r["t"]<=hits[-1]["t"] for r in stage("A03","accepted")):
                continue
            if hits:add("A03","ended_after_long_occlusion",actors,*hits);break
        progress=select("tactic-progress")
        for name,cond in (
            ("physical_progress",lambda d:.05<d.get("ProgressMeters",0)<2.5 and d.get("MovementSeconds",0)>0 and d.get("State")=="tracking"),
            ("paused_on_known_activity",lambda d:d.get("State")=="paused" and d.get("Pause") in ("native-priority","grenade-escape","door","hands","path","shooting")),
            ("actual_arrival",lambda d:d.get("State")=="arrived")
        ):
            hit=next((r for r in progress if cond(r["data"]["sample"])),None)
            if hit:add("A12",name,actors,hit)
        requests=[r for r in select("tactic-stage",stage="requested") if r["data"].get("feature") in ("A01","A02","A03")]
        mark("A13","request_yield_and_correct_native_start",requests,stage("A13","returned"),stage("A13","native-decision"),stage("A13","started"))
        for sample in select("native-animation",tacticalOwner=False):
            if sample["data"].get("stableSeconds",0)<.35 or not sample["data"].get("kind"):continue
            if any(sample["t"]-sample["data"]["stableSeconds"]<=r["t"]<=sample["t"] for r in requests):continue
            add("A13","native_animation_kept_ownership",actors,sample)
            break
        gait=[r for r in select("tactic-search") if r["data"].get("stage") in ("quiet-engage","quiet-search") and not r["data"].get("running") and r["data"].get("speed",1)<1]
        restored = [r for r in select("tactic-gait",stage="native-restored") if
                    0 < r["data"].get("quietSpeed",0) < r["data"].get("speed",0) and
                    (r["data"].get("running") or r["data"].get("visible"))]
        mark("P02","native_gait_restored",gait,restored)
        quiet=select("tactic-search",stage="silent-search",running=False)
        # Reacquisition is a new opponent cue delivered only after forgetting the previous mark.
        cue_and_search = chain(stimulus("single-loot-cue"), quiet)
        if cue_and_search:
            for return_event in stimulus("new-contact-after-release"):
                walking = walked_to_mark(select("tactic-contact",visible=False), cue_and_search[-1]["t"], return_event["t"])
                finish = chain([return_event], visible)
                if walking and finish:
                    add("P08","walked_to_sound_then_reacquired",actors,*cue_and_search,*walking,*finish)
                    break
        for ev in evidence["P08"]:
            if ev.get("naturalSoundWalk") and (ev["episode"], ev["actor"], ev["target"]) == actors:
                checks["P08"]["walked_to_sound_then_reacquired"].append(ev)
        mark("P09","fresh_evidence_reacquired",select("tactic-search",stage="search-check-position-empty"),stimulus("new-contact-after-release"),visible)
        stalled=select("tactic-search",stage="search-stalled-before-first-move")
        for row in stalled:
            if not any(row["t"]-1<=r["t"]<=row["t"] for r in select("tactic-contact",visible=False,visited=False)):continue
            dropped=[r for r in stimulus("first-locomotion-input-withheld") if row["t"]-r["t"]>=44.9]
            if not dropped:continue
            add("P09","unstarted_search_released",actors,dropped[0],row)
            break
        for r in select("environment-site"):
            d=r["data"];site=d.get("site");trace=d.get("trace",{})
            spec={"indoor-roof":("indoor_roof","Indoor","indoor","detected"),
                  "outside-overhang":("outdoor_overhang","Outdoor","outdoor","detected"),
                  "outside-clear":("outdoor_sky","Outdoor","outdoor","clear-to-limit")}.get(site)
            if not spec:continue
            k,area,native,geom=spec
            if (d.get("mapEnvironment"),trace.get("Reported"),trace.get("Ceiling"))!=(area,native,geom):continue
            if d.get("stableSeconds",0)<.6 or trace.get("EftIndoor")!=(native=="indoor") or trace.get("Conflict") or d.get("geometry")!=geom:continue
            if geom=="detected" and not d.get("collider"):continue
            if not checks["P10"][k]:add("P10",k,actors,r)
    for an,a in near:
        item=next(((bn,b) for bn,b in far if an==bn and b["data"]["tactic"]!=a["data"]["tactic"]),None)
        if item:
            bn,b=item;checks["A02"]["different_near_and_distant_cover_choices"].append({
                "near":{"actor":an[1],"target":an[2],"episode":an[0],"t":a["t"],"action":a["data"]["tactic"]},
                "far":{"actor":bn[1],"target":bn[2],"episode":bn[0],"t":b["t"],"action":b["data"]["tactic"]}})
            break
    contracts = {}
    for key, clauses in checks.items():
        complete = all(clauses.values())
        if complete and key in ("A03", "A12", "P02", "P08"):
            actors = ({(entry["episode"], entry["actor"], entry["target"]) for entry in items}
                      for items in clauses.values())
            complete = bool(set.intersection(*actors))
        contracts[key] = {"complete":complete, "checks":clauses}
    return contracts
