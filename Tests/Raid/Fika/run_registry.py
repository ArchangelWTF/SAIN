"""Drive the late door, concurrent use, movement and remote shooter checks in the same DEV raid."""
import time
from ready import command,folder,last,records
from run_cases import snapshot,wait,since,now

def state(role,kind):
    return [r for r in records(role) if r["kind"]==kind]

def execute():
    limit=time.monotonic()+300
    while time.monotonic()<limit:
        host,observer=snapshot()
        players=host.get("players") or []
        if (str(host.get("world")).lower()==str(observer.get("world")).lower()=="factory4_day"
                and host.get("group") and host.get("group")==observer.get("group") and host.get("doorReady")
                and any(p["type"]=="ObservedPlayer" for p in players) and state("Observer","deploy")):
            break
        time.sleep(2)
    else: raise RuntimeError("Host and observer did not enter the same Factory world")
    print("Both peers joined Factory",flush=True)
    leaves=state("Headless","before-arrival")
    if leaves: door=leaves[-1]["data"]["id"]
    else:
        command("Both","doors")
        common=wait(lambda:{d["id"] for d in last(records("Headless"),"doors")}&{d["id"] for d in last(records("Observer"),"doors")},20,"No common door")
        door=sorted(common)[0]
    # Native client placement can complete before the camera and SAIN initial snapshot.
    time.sleep(4)
    start=now()
    command("Both","watch-door|"+door)
    wait(lambda: since("Observer",start,"door"),15,"No observer door sample")
    wait(lambda: since("Headless",start,"door"),15,"No headless door sample")
    start_clock=time.time()
    wait(lambda:any(r["data"]["id"]==door and r["data"]["applied"]
                    for r in state("Observer","received-door")) or time.time()-float(start_clock)>15,
         20,"Late door observation timed out")
    command("Headless","door-correction|reverse")
    wait(lambda: since("Headless",start,"published-door"),8,"Authority did not send the correction")
    command("Observer","human-door|"+door+"|close")
    time.sleep(7)
    movement_done=False
    filmed=None
    deadline=time.monotonic()+310
    while time.monotonic()<deadline:
        if not movement_done:
            host,observer=snapshot()
            candidates={p["id"] for p in (observer.get("players") or []) if p["type"]=="ObservedPlayer"}
            members=[p["id"] for p in (host.get("players") or []) if p["type"]=="FikaBot" and p["id"] in candidates]
            if members:
                subject=members[0]
                command("Both","watch-bot|"+subject)
                time.sleep(3)
                command("Headless","recover")
                time.sleep(4)
                from verify_network import verdicts
                movement_done=verdicts(folder)["features"].get("C06",{}).get("verified",False)
                if movement_done:
                    command("Both","squad-start")
        pairs=state("Headless","registry-squad")
        if pairs and movement_done and filmed is None:
            filmed=pairs[-1]["data"]["lead"]
            command("Observer","film-throw|"+filmed)
            (folder/"registry-film.txt").write_text(filmed,encoding="utf-8")
        shots=state("Headless","squad-throw-effect")
        if any(x["data"]["stage"]=="released-with-holder" for x in shots) and movement_done:break
        time.sleep(3)
    if filmed is not None:
        time.sleep(2)
        command("Observer","finish-clip")
        time.sleep(1.5)
    print("Real remote shot results",[(r["data"]["stage"],r["data"]["human"]) for r in state("Headless","squad-throw-effect")],flush=True)

if __name__=="__main__":
    execute()
    from verify_registry import check
    result=check(folder)
    if not (result["initialAppliedBeforeRepublish"] and result["concurrentHuman"]
            and (result["movement"] or {}).get("verified") and result["attributedThrows"]):
        raise SystemExit("Incomplete registry trial. Inspect the two peer logs.")
