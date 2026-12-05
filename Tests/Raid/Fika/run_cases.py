"""Drive the three replication cases in a single existing local two-peer Factory raid."""
from datetime import datetime, timezone
import time
from ready import command, folder, last, records


def since(role, after, kind):
    return [r for r in records(role) if r["utc"] >= after and r["kind"] == kind]


def now():
    return datetime.now(timezone.utc).isoformat(timespec="milliseconds").replace("+00:00", "Z")[:-1]


def wait(predicate, timeout, description):
    end = time.monotonic() + timeout
    while time.monotonic() < end:
        result = predicate()
        if result:
            return result
        time.sleep(0.7)
    raise RuntimeError(description)


def snapshot():
    start = now()
    command("Both", "status")
    return [wait(lambda: since(role, start, "status"), 20, role+" status timeout")[-1]["data"]
            for role in ["Headless", "Observer"]]


def operate():
    end = time.monotonic() + 260
    while time.monotonic() < end:
        host, obs = snapshot()
        print("world", host["world"], obs["world"], "peers", host["group"], obs["group"],
              "transport", host["doorReady"], flush=True)
        bots={p["id"] for p in (host["players"] or []) if p["type"]=="FikaBot"}
        visible={p["id"] for p in (obs["players"] or []) if p["type"]=="ObservedPlayer"}
        if (str(host["world"]).lower() == str(obs["world"]).lower() == "factory4_day" and
                host["group"] and host["group"] == obs["group"] and host["server"] and not obs["server"]
                and host["doorReady"] and bots & visible):
            break
        time.sleep(5)
    else:
        raise RuntimeError("Two co-located Factory peers not established")
    started = now()
    command("Both", "doors")
    host_doors, obs_doors = [wait(lambda: since(role, started, "doors"), 15,role+" did not enumerate doors")[-1]["data"]
                              for role in ("Headless","Observer")]
    common = {d["id"] for d in host_doors} & {d["id"] for d in obs_doors}
    if not common:
        raise RuntimeError("No matching closed door in the two worlds")
    door = next((x for area in ["Areas_00004","Areas_00019","Areas_00021"] for x in sorted(common) if x.endswith(area)), sorted(common)[0])
    for action in ("reverse","recovery"):
        start = now()
        command("Both","watch-door|"+door)
        wait(lambda: since("Observer",start,"door"), 8,"Observer could not see selected leaf")
        wait(lambda: since("Headless",start,"door"), 8,"Host could not see selected leaf")
        time.sleep(2.2)
        command("Headless","door-correction|"+action)
        wait(lambda: since("Headless",start,"published-door"), 10,"Door command failed "+action)
        try:
            wait(lambda: any(r["data"]["id"] == door and r["data"]["applied"]
                             for r in since("Observer", start, "received-door")), 7, "Door receipt absent "+action)
        except RuntimeError as err:
            print(err,flush=True)
        time.sleep(10)
    end = time.monotonic()+120
    attempted = set()
    while time.monotonic()<end:
        host, obs=snapshot()
        replicas={p["id"] for p in (obs["players"] or [])}
        ids=[p["id"] for p in (host["players"] or []) if p["type"]=="FikaBot" and p["id"] in replicas and p["id"] not in attempted]
        if not ids:
            time.sleep(5)
            continue
        subject=ids[0]
        attempted.add(subject)
        start=now()
        command("Both","watch-bot|"+subject)
        wait(lambda: since("Observer",start,"body"), 12,"Observer didn't find bot")
        time.sleep(2)
        command("Headless","recover")
        time.sleep(12)
        if since("Headless",start,"relocated"):
            print("Network movement captured; verify both trajectories and clips.",flush=True)
            return
    raise RuntimeError("No replicated repositioning captured")


if __name__=="__main__":
    operate()
