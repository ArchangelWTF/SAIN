"""Correlate SAIN and ORBIT by Unity frame. The latter journal includes only slow frames."""
import argparse
import collections
import csv
import json
import statistics
from pathlib import Path


def report(label, rows):
    if not rows:
        print(label, "no samples")
        return
    times = sorted(cost for _, cost in rows)
    peak = max(rows, key=lambda pair: pair[1])
    print(f"{label} | {len(rows):,} frames | mean {statistics.mean(times):.3f} ms | "
          f"p95 {times[int(.95*(len(times)-1))]:.3f} | p99 {times[int(.99*(len(times)-1))]:.3f} | "
          f"max {peak[1]:.3f} at F{peak[0]} | >3 ms {sum(t>3 for t in times)} | "
          f">16.67 ms {sum(t>16.67 for t in times)}")


def loop_samples(path, deltas):
    """Match the rendered interval to the same Unity frame, not the gap between Update callbacks."""
    if not path:
        return {}
    with path.open(encoding="utf-8-sig") as source:
        records = {int(r["frame"]): r for r in csv.DictReader(source) if int(r["frame"]) in deltas}
    differences = [abs(float(r["main_thread_ms"]) - deltas[f]) for f, r in records.items()
                   if float(r["main_thread_ms"]) > 0]
    if not differences or statistics.median(differences) > 2:
        raise ValueError("Check that the Telemetry capture covers the same rendered frames")
    return records


def report_hitches(folder, samples, deltas, other, telemetry):
    details = folder / "sain-hitches.csv"
    if not details.exists() and not telemetry:
        return
    largest = {}
    if details.exists():
        with details.open(encoding="utf-8-sig") as source:
            for row in csv.DictReader(source):
                frame, cost = int(row["frame"]), float(row["selfMs"])
                if frame in samples and (frame not in largest or cost > largest[frame][0]):
                    largest[frame] = (cost, row["method"])
    stages = loop_samples(telemetry, {f: v for f, v in deltas.items() if f in samples})
    print("Longest rendered frames and largest measured SAIN spikes (overlapping times, do not add)")
    by_duration = sorted((f for f in samples if deltas.get(f, 0) >= 100), key=deltas.get, reverse=True)
    by_cost = sorted((f for f in samples if samples[f][1] >= 10), key=lambda f: -samples[f][1])
    for frame in dict.fromkeys(by_duration[:8] + by_cost[:8]):
        elapsed = f"{deltas[frame]:.2f}" if frame in deltas else "unknown"
        parts = [f"F{frame} frame {elapsed}", f"SAIN {samples[frame][1]:.2f}"]
        if frame in largest:
            ms, name = largest[frame]
            parts.append(f"{name} self {ms:.2f}")
        if frame in other:
            parts.append(f"ORBIT Update {other[frame][1]:.2f}")
        if frame in stages:
            row = stages[frame]
            measured = [(float(v), k) for k, v in row.items()
                        if k.startswith("stage_") and k.endswith("_ms") and v and float(v) > 0]
            if measured:
                ms, stage = max(measured)
                parts.append(f"{stage[6:-3]} {ms:.2f}")
            parts.append(f"GC count {row['gc_gen0_delta']}")
        print(" | ".join(parts))


def compare(folder, orbit, telemetry=None):
    with (folder / "sain-frames.csv").open() as stream:
        rows = list(csv.DictReader(stream))
        deltas = {int(r["frame"]): float(r["frameMs"]) for r in rows if r.get("frameMs")}
        samples = {int(r["frame"]): (float(r["realtime"]), float(r["sainMainMs"]))
                   for r in rows}
    launch, end, other = None, None, {}
    drift = []
    if orbit:
        with orbit.open(encoding="utf-8-sig") as source:
            for line in source:
                batch = json.loads(line)
                if batch.get("RaidStartedAt") is not None:
                    launch, end = batch["RaidStartedAt"], batch["SavedAt"]
                for hit in batch.get("Hitches", []):
                    if hit["Frame"] in deltas and hit.get("FrameMs") is not None:
                        drift.append(abs(deltas[hit["Frame"]] - hit["FrameMs"]))
                    if hit.get("UpdateMatched") and hit.get("OrbitUpdateMs") is not None:
                        other[hit["Frame"]] = (hit["ObservedAt"], hit["OrbitUpdateMs"])
        if launch is None:
            raise ValueError("ORBIT has no gameplay start marker")
        shared = [abs(samples[f][0] - other[f][0]) for f in samples.keys() & other.keys()]
        if not shared or statistics.median(shared) > .5:
            raise ValueError("These SAIN and ORBIT files do not appear to share a frame clock")

    if drift:
        print(f"Rendered delta mismatch >0.1 ms: {sum(d > .1 for d in drift)}/{len(drift)} shared frames")
    for label, source in [("SAIN", samples), ("ORBIT recorded hitches", other)]:
        if not source:
            continue
        if launch is None:
            report(label + " complete capture including loading", [(f,v) for f,(_,v) in source.items()])
            continue
        for scope, limit in [("first 120 s", min(launch + 120,end)), ("gameplay", end)]:
            report(label + " " + scope, [(f,v) for f,(t,v) in source.items() if launch<=t<=limit])

    totals, calls = collections.Counter(), collections.Counter()
    with (folder / "sain-methods.csv").open() as stream:
        for row in csv.DictReader(stream):
            key = row["method"]
            totals[key] += float(row["selfMs"])
            calls[key] += int(row["calls"])
    print("Cumulative SAIN self time, complete capture including loading")
    for name, value in totals.most_common(12):
        print(f"{value:10.2f} ms {calls[name]:10,d} calls  {name}")
    gameplay = {f: pair for f, pair in samples.items() if launch is None or launch <= pair[0] <= end}
    report_hitches(folder, gameplay, deltas, other, telemetry)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("--orbit", type=Path)
    parser.add_argument("--telemetry", type=Path, help="frames.csv from a simultaneous ODT capture")
    args = parser.parse_args()
    compare(args.folder, args.orbit, args.telemetry)
