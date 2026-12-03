"""Correlate native door events, actors and physical observations within one DEV raid."""
import argparse
from collections import defaultdict
import json
import math
from pathlib import Path

from entry_thresholds import audit_thresholds
from entry_blocker import audit_entry_blocker
from door_support_evidence import simultaneous_support
from door_approach_evidence import rejected_approaches
from door_step_evidence import step_returns
from door_item_evidence import other_door_feints, other_door_interruptions


def audit(rows, surveys=()):
    results = {f"D{i:02}": [] for i in range(1, 16)}
    by_actor = defaultdict(list)
    missing_projectile_observers = set()
    for row in rows:
        if row.get("kind") == "missing-event" and row.get("data") == "OnOwnProjectile":
            missing_projectile_observers.add((row.get("episode"), row.get("id")))
        if row.get("id") and isinstance(row.get("data"), dict):
            by_actor[row.get("episode"), row["id"]].append(row)

    def store(key, actor, episode, link, variant, chain):
        if not chain or any(r is None for r in chain):
            return
        results[key].append(dict(actor=actor, episode=episode, link=link, variant=variant,
                                 times=[round(r["t"], 3) for r in chain]))

    leases = defaultdict(list)
    for (episode, actor), events in by_actor.items():
        events.sort(key=lambda r:r["t"])
        for r in events:
            d = r["data"]
            if r["kind"] == "door-action" and d.get("action") in {
                    "reservation.acquired", "reservation.refused", "reservation.released"} and isinstance(d.get("door"), int) and d["door"] >= 0:
                leases[episode, d["door"]].append(r)
        setups = [r for r in events if r["kind"] == "door-setup"]
        if len(setups) != 1:
            continue
        setup = setups[0]["data"]
        link, door = setup["link"], setup["door"]
        for other_link, chain in other_door_interruptions(events, link, setup["hostile"]):
            store("D13", actor, episode, other_link, "visible-interruption", chain)
        if (episode, actor) not in missing_projectile_observers:
            for other_link, chain in other_door_feints(events, link, setup["hostile"]):
                store("D05", actor, episode, other_link, "grenade-in-hands-then-firearm", chain)
        samples = [r for r in events if r["kind"] == "door-body" and r["data"].get("link") == link
                   and r["data"].get("target") == setup["hostile"]]
        actions = [r for r in events if r["kind"] == "door-action" and r["data"].get("door") == link]
        def capture(key, name, *chain):
            store(key, actor, episode, link, name, chain)
        for variant, proof in rejected_approaches(events, link, setup["hostile"]):
            capture("D01", variant, *proof)
        seen_members = set()
        for team in events:
            data = team["data"]
            if (team["kind"] != "door-team" or data.get("leader") != actor or data.get("link") != link or
                data.get("hostile") != setup["hostile"] or not data.get("sameNativeGroup") or not data.get("sameSainGroup")):
                continue
            mate = data.get("ally")
            if not mate or mate in (actor, setup["hostile"]) or mate in seen_members:
                continue
            seen_members.add(mate)
            member_events = sorted((r for r in by_actor.get((episode,mate),[]) if r["t"] >= team["t"]),key=lambda r:r["t"])
            for variant, proof in rejected_approaches(member_events, link, setup["hostile"],holder=actor):
                if variant == "declined-claimed-door":
                    store("D01", mate, episode, link, variant, (team,*proof))
        def first(seq, after=-1, before=math.inf):
            return next((r for r in seq if after <= r["t"] < before), None)
        def mark(name, after=-1, before=math.inf):
            return first((r for r in actions if r["data"].get("action") == name), after, before)
        def body(check, after=-1, before=math.inf):
            return first((r for r in samples if check(r["data"])), after, before)
        def dot(p, axis):
            return sum((c-o)*v for c,o,v in zip(p,setup["center"],setup[axis]))
        def spot(r):
            return r["data"]["position"]
        def same_side(p):
            return dot(p,"normal") * dot(setup["start"],"normal") > 0

        starts = [r for r in actions if r["data"]["action"].startswith(("door.start.", "door.role.start."))]
        for i,start in enumerate(starts):
            a = start["t"]
            limit = starts[i+1]["t"] if i+1 < len(starts) else math.inf
            end = first((r for r in actions if r["data"]["action"].startswith("door.end.")), a, limit)
            b = end["t"]+.001 if end else limit
            reached = body(lambda d: d["nativeDecision"] == "DoorTactic" and d["activeDoor"] == link and
                           d["step"] not in ("None", "MoveToStack") and same_side(d["position"]) and
                           d.get("stack") is not None and math.dist(d["position"],d["stack"])<.85, a,b)
            approach = body(lambda d: d["step"] == "MoveToStack" and d["activeDoor"] == link, a,b)
            if approach and reached and math.dist(spot(approach),spot(reached)) >= .4:
                capture("D01","reached-frame-side",start,approach,reached)
            jump = mark("door.jumpOut",a,b)
            if jump:
                air = body(lambda d: not d["ground"],jump["t"],b)
                returned = mark("door.jumpBack",jump["t"],b)
                if air and returned:
                    landed = body(lambda d: d["ground"] and d["step"] not in ("PeekOut","PeekBack")
                                  and math.dist(d["position"],spot(jump)) < 1.4,returned["t"],b)
                    capture("D02","airborne-and-returned",jump,air,returned,landed)
            across = mark("step.RunByAcross",a,b)
            turn = mark("step.RunByTurn",a,b)
            back = mark("step.RunByBack",a,b)
            done = mark("door.runBy.doneAngle",a,b) or mark("door.runBy.done",a,b)
            if across and turn and back and done and across["t"] < turn["t"] < back["t"] <= done["t"]:
                slower = body(lambda d: math.dist(d["velocity"],(0,0,0)) < 1.2,turn["t"],back["t"])
                if dot(spot(across),"axis") * dot(spot(turn),"axis") < 0 and math.dist(spot(turn),spot(done)) > .7:
                    capture("D03","passed-open-frame-turned-and-returned",across,turn,slower,back,done)
            for path in step_returns(actions, samples, a, b):
                capture("D04", "body-peek-and-return", *path)
            fake = mark("fakeNade.drawn",a,b)
            if fake:
                held = body(lambda d:d["grenade"],max(a,fake["t"]-.8), min(b,fake["t"]+1))
                ready = body(lambda d:d["ready"],fake["t"],b)
                actual = [r for r in events if r["kind"]=="projectile" and ready and fake["t"]<=r["t"]<=ready["t"]]
                if not actual and (episode, actor) not in missing_projectile_observers:
                    capture("D05","grenade-in-hands-then-firearm",fake,held,ready)
            med = mark("fakeHeal.started",a,b) or mark("fakeStim.started",a,b)
            if med:
                inhand = body(lambda d:d["meds"],med["t"],b)
                cancel = mark("step.FakeHealCancel",med["t"],b) or mark("fakeStim.cancelled",med["t"],b)
                if inhand and cancel:
                    ready = body(lambda d:d["ready"],max(inhand["t"],cancel["t"]),b)
                    receipt = mark("fakeMedical.returnedUnspent",cancel["t"],b)
                    if not mark("fakeMedical.consumed",med["t"],b) and not mark("fakeMedical.yield",med["t"],b):
                        capture("D06","medical-item-in-hands-cancelled-and-recovered",med,inhand,cancel,receipt,ready)
            entered = mark("door.clear.entered",a,b)
            if entered and not same_side(spot(entered)):
                source = start["data"]["action"]
                key = "D08" if source.startswith("door.start.search.") else "D07"
                if start["data"]["plan"] == "Clear" and mark("step.ClearDash",a,b):
                    if key=="D07": capture(key,"selected-clear-and-physically-entered",start,entered)
                    else:
                        metadata=body(lambda d:isinstance(d.get("knownAge"),(int,float)),a-.55,a+.55)
                        if metadata:
                            d=metadata["data"]
                            mode="fresh" if d["knownAge"]<=1.5 else "extended" if 60<=d["knownAge"]<=120 else "ordinary"
                            capture(key,mode,start,metadata,entered)
            held = [r for r in samples if a<=r["t"]<b and r["data"]["step"]=="Hold" and r["data"]["activeDoor"]==link]
            if len(held)>=2 and held[-1]["t"]-held[0]["t"]>=2 and math.dist(spot(held[0]),spot(held[-1]))<.75:
                aim = next((r for r in held if sum((c-p)*f for c,p,f in zip(setup["center"],spot(r),r["data"]["facing"])) >
                            math.dist(setup["center"],spot(r))*.65),None)
                if start["data"]["plan"] in ("Trap","Ambush"): capture("D09","held-and-watched-the-mouth",start,held[0],aim,held[-1])
                if start["data"]["action"].startswith("door.start.hold."):
                    choice = mark("door.hold.stay",a-.05,b) or mark("door.hold.reposition",a-.05,b)
                    capture("D10","selected-and-held-" + (choice["data"]["action"].split(".")[-1] if choice else "unknown"),
                            choice,held[0],held[-1])
            team=first((r for r in events if r["kind"]=="door-team" and r["data"].get("thirdHostile") is True
                        and r["data"].get("third") not in (None,actor,setup["hostile"]) and r["data"].get("link")==link))
            interrupted = (mark("door.abort.otherEnemyActive",a,b) or mark("door.abort.closeGunfire",a,b)
                           or mark("door.abort.otherEnemyOnOurSide",a,b)
                           or (end if end and end["data"]["action"].endswith(".goalEnemyChanged") else None))
            if interrupted and end and team:
                restarted = first(starts[i+1:], end["t"])
                if restarted:
                    following = starts[i+2]["t"] if i+2 < len(starts) else math.inf
                    second_end = first((r for r in actions if r["data"]["action"].startswith("door.end.")),
                                       restarted["t"], following)
                    stop = second_end["t"] if second_end else following
                    requested = mark("door.resumeRequested", end["t"], restarted["t"]+.001)
                    # The new mover publishes resume only when it accepts the approach or reaches the stack.
                    # Earlier builds emitted it before planning. Those need independent body evidence.
                    confirmed = mark("door.resume", restarted["t"], stop) if requested else None
                    legacy = mark("door.resume", end["t"], restarted["t"]+.001) if not requested else None
                    targets = [r for r in events if r["kind"] in ("door-body","bot") and "target" in r["data"]]
                    other = first((r for r in targets if r["data"]["target"] == team["data"]["third"]),
                                  max(team["t"], interrupted["t"]), restarted["t"])
                    if other is None:
                        # The target can switch on the tick *before* the door session detects it.
                        # Use only the most recent body sample, from this session and registered third.
                        lower = max(team["t"], a, interrupted["t"] - .5)
                        latest = next((r for r in reversed(targets) if lower <= r["t"] < interrupted["t"]), None)
                        if latest and latest["data"]["target"] == team["data"]["third"]:
                            other = latest
                    restored = body(lambda d: d["nativeDecision"]=="DoorTactic" and d["activeDoor"]==link,
                                    restarted["t"], min(stop, restarted["t"]+3))
                    if confirmed:
                        capture("D12","third-party-target-then-resumed-door",
                                team,interrupted,end,other,requested,restarted,confirmed,restored)
                    elif legacy and restored:
                        moved = body(lambda d: d["nativeDecision"]=="DoorTactic" and d["activeDoor"]==link
                                     and math.dist(d["position"],restored["data"]["position"]) >= .4,
                                     restored["t"],stop)
                        capture("D12","third-party-target-then-resumed-door",
                                team,interrupted,end,other,legacy,restarted,restored,moved)
            sound = mark("trick.cancelledOnSound",a,b)
            if sound:
                hidden = body(lambda d:not d["visible"],max(a,sound["t"]-.5),sound["t"]+.5)
                ready = body(lambda d:d["ready"] and d["step"]=="Hold",sound["t"],b)
                capture("D13","heard-interruption",sound,hidden,ready)
            # The native hands window can outlive the session that opened it.
            # A later door selection begins a new attribution interval.
            escape = mark("emergencyRetreat.start",a,min(limit,b+4))
            if escape:
                onset = escape["t"]
                stop = min(limit,onset+5.25)
                seen = body(lambda d:d["visible"] and not d["ready"],max(a,onset-.6),min(stop,onset+.6))
                move = mark("emergencyRetreat.move",onset,stop)
                hold = mark("emergencyRetreat.hold",onset,stop)
                branch = move or hold
                if branch and seen:
                    choice = "Retreat" if move else "Freeze"
                    start_body = body(lambda d:d["nativeDecision"] == choice,
                                      max(seen["t"],branch["t"]-.15),min(stop,branch["t"]+.6))
                    if start_body:
                        def body_matches(d):
                            if d["nativeDecision"] != choice: return False
                            delta = math.dist(spot(start_body),d["position"])
                            return delta >= .18 if move else delta <= .18
                        actual = body(body_matches,start_body["t"]+.15,stop)
                        if actual:
                            ready = body(lambda d:d["ready"],max(seen["t"]+.001,actual["t"]),min(limit,onset+7))
                            capture("D13","visible-interruption",escape,seen,branch,start_body,actual,ready)

        refused=first((r for r in actions if r["data"]["action"].startswith("door.planFailed.noStackPointOnNavmesh")))
        if refused:
            request=first((r for r in events if r["kind"]=="door-opportunity" and r["data"].get("entry")=="ShallHoldDoor"
                           and r["data"].get("reason")=="noStackPointOnNavmesh"),refused["t"]-.01,refused["t"]+.06)
            if request is None:
                # The native hold selector can run before the fixture polls it.
                request=first((r for r in events if r["kind"]=="door-action" and
                               r["data"].get("action")=="door.holdReject.noStackPointOnNavmesh"),
                              refused["t"],refused["t"]+.035)
            fallback=body(lambda d:d["nativeDecision"]!="DoorTactic" and d["plan"]=="None",refused["t"],refused["t"]+1)
            capture("D10","refused-unusable-frame",request,refused,fallback)

        for team in (r for r in events if r["kind"]=="door-team" and r["data"].get("sameSainGroup")
                     and r["data"].get("sameNativeGroup") and r["data"].get("link")==link):
            mate=team["data"].get("ally")
            if not mate or mate in (actor,setup["hostile"]): continue
            mates=by_actor.get((episode,mate),[])
            for assignment in (r for r in actions if r["data"]["action"] in ("door.role.overwatchAssigned","door.role.rearGuardAssigned")):
                role="Overwatch" if assignment["data"]["action"]=="door.role.overwatchAssigned" else "RearGuard"
                at=assignment["t"]
                picked=first((r for r in mates if r["kind"]=="door-action" and r["data"].get("door")==link and
                              r["data"].get("action")=="door.role.start."+role),at,at+3.1)
                if not picked: continue
                release=first((r for r in actions if r["data"].get("action")=="reservation.released"),at)
                if not release: continue
                own_end=first((r for r in mates if r["kind"]=="door-action" and r["data"].get("door")==link and
                               r["data"].get("action","").startswith("door.end."+role+".")),picked["t"])
                if not own_end or own_end["t"]+.15<release["t"]: continue
                settled=[r for r in mates if r["kind"]=="door-body" and picked["t"]<=r["t"]<=release["t"] and
                         r["data"].get("sessionDoor")==link and r["data"].get("supportLeader")==actor and
                         r["data"].get("plan")==role and r["data"].get("nativeDecision")=="DoorTactic" and
                         r["data"].get("target")==setup["hostile"] and r["data"].get("step")=="Hold" and
                         r["data"].get("supportPoint") and math.dist(r["data"]["position"],r["data"]["supportPoint"])<=1.15]
                if not settled or settled[-1]["t"]-settled[0]["t"]<.75: continue
                leader=body(lambda d:d["activeDoor"]==link and d["nativeDecision"]=="DoorTactic",
                            settled[0]["t"]-.15,settled[-1]["t"]+.15)
                capture("D11",role,team,assignment,picked,leader,settled[0],settled[-1],release,own_end)

        squad = simultaneous_support(by_actor, episode, actor, link, setup["hostile"],
                                     [r for r in events if r["kind"]=="door-team"], actions)
        if squad:
            store("D11",squad[1]["id"],episode,link,"simultaneous-posts-and-release",squad)

        for trace in audit_entry_blocker(events, actor, setup):
            capture("D15", "blocked-and-restored", *trace)
        transit = [r for r in events if r["kind"]=="transit" and r["data"].get("door")==door]
        chain = []
        for r in transit:
            phase = r["data"].get("phase")
            if phase=="entry-native-request-refused" and len(chain)>=2:
                # The native eligibility recheck or the game's request itself refused this attempt.
                # Cover a full second after release and reject any breach attributed to this subject.
                observed = [b for b in samples if r["t"]<=b["t"]<=r["t"]+1.6]
                breached = mark("door.clear.entered",r["t"],r["t"]+1.6) or first(
                    (t for t in transit if t["data"].get("phase")=="entry-native-breach-observed"),
                    r["t"]-.1,r["t"]+1.6)
                continuous = (len(observed)>=4 and observed[0]["t"]<=r["t"]+.4 and
                              observed[-1]["t"]-observed[0]["t"]>=1 and
                              all(right["t"]-left["t"]<=.4 for left,right in zip(observed,observed[1:])))
                if continuous and not breached and all(
                    b["data"].get("movement") not in (None,"BreachDoor") and same_side(b["data"]["position"]) for b in observed):
                    capture("D15","native-refusal",*chain,r,observed[0],observed[-1])
            if phase in ("entry-reservation-acquired","entry-reservation-inherited"): chain = [r]
            elif chain and phase == ("entry-selected","entry-native-kick-requested","entry-native-breach-observed",
                                     "entry-crossing","entry-crossing-completed")[len(chain)-1]:
                chain.append(r)
                if len(chain)==6:
                    animated = body(lambda d:d["movement"]=="BreachDoor",chain[2]["t"],chain[4]["t"])
                    recovered = body(lambda d:d["ready"] and d["broken"] and d["nativeState"]=="Open" and
                                     not same_side(d["position"]),chain[4]["t"],chain[-1]["t"]+.65)
                    capture("D15","attributed-native-animation-and-recovered-crossing",*chain,animated,recovered)
                    chain = []
            elif phase and phase.startswith("entry-") and phase not in ("entry-reservation-released",):
                chain = []

    teams = {}
    for r in rows:
        if r.get("kind") != "door-team":
            continue
        data = r["data"]
        leader, ally = data.get("leader"), data.get("ally")
        if leader and ally and ally != leader and data.get("sameNativeGroup") and data.get("sameSainGroup"):
            teams.setdefault((r.get("episode"), data.get("link"), frozenset((leader, ally))), r)
    for (episode, link, members), team in teams.items():
        owner = denied = None
        events = (r for r in leases[episode, link] if r["id"] in members)
        for r in sorted(events, key=lambda e: e["t"]):
            action = r["data"]["action"]
            if action=="reservation.acquired": owner,denied = r,None
            elif action=="reservation.refused" and r["t"]>=team["t"] and owner and owner["id"]!=r["id"]: denied = r
            elif action=="reservation.released" and owner and owner["id"]==r["id"]:
                store("D14",r["id"],episode,link,"unique-owner-contention-and-release",[team,owner,denied,r])
                owner = denied = None
    requires = {"D08":{"fresh","extended"}, "D10":{"selected-and-held-stay","selected-and-held-reposition","refused-unusable-frame"},
                "D13":{"heard-interruption","visible-interruption"},
                "D15":{"attributed-native-animation-and-recovered-crossing","native-refusal","blocked-and-restored"}}
    requires["D11"] = {"simultaneous-posts-and-release"}
    requires["D01"] = {"reached-frame-side", "declined-unusable-frame", "declined-claimed-door"}
    def verdict(key,evidence):
        variants={e["variant"] for e in evidence}
        missing=sorted(requires.get(key,set())-variants)
        return {"evidence":evidence,"missingVariants":missing,
                "result":"not-demonstrated" if not evidence else "partial" if missing else "observed"}
    return {"features":{key:verdict(key,data) for key,data in results.items()},
            "entryThresholds":audit_thresholds(rows,surveys)}


if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("run",type=Path)
    parser.add_argument("--output",type=Path)
    parser.add_argument("--survey",type=Path,action="append",default=[])
    args=parser.parse_args()
    file=args.run/"lot35.jsonl" if args.run.is_dir() else args.run
    with file.open(encoding="utf-8-sig") as src:
        sources = [file.parent/"factory-survey.json",*args.survey]
        surveys=[(p.parent.name,json.loads(p.read_text(encoding="utf-8-sig"))) for p in sources if p.is_file()]
        report=audit([json.loads(line) for line in src if line.strip()],surveys)
    output=json.dumps(report,indent=2,ensure_ascii=False)
    if args.output: args.output.write_text(output+"\n",encoding="utf-8")
    print(output)
