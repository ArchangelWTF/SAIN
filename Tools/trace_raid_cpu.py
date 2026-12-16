"""Capture Windows process and Unity main-thread CPU for the next SAIN performance log."""
import argparse
import bisect
import csv
import ctypes
from ctypes import wintypes
from datetime import datetime
import json
from pathlib import Path
import time


class CpuClock:
    def __init__(self, process_id, thread_id):
        self.api = ctypes.WinDLL("kernel32", use_last_error=True)
        for name in ("OpenProcess", "OpenThread"):
            fn = getattr(self.api, name)
            fn.argtypes = [wintypes.DWORD, wintypes.BOOL, wintypes.DWORD]
            fn.restype = wintypes.HANDLE
        for name in ("GetProcessTimes", "GetThreadTimes"):
            fn = getattr(self.api, name)
            fn.argtypes = [wintypes.HANDLE] + [ctypes.POINTER(wintypes.FILETIME)] * 4
        self.api.CloseHandle.argtypes = [wintypes.HANDLE]
        self.api.WaitForSingleObject.argtypes = [wintypes.HANDLE, wintypes.DWORD]
        self.process = self.api.OpenProcess(0x1000 | 0x100000, False, process_id)
        self.thread = self.api.OpenThread(0x0800, False, thread_id)
        if not self.process or not self.thread:
            error = ctypes.WinError(ctypes.get_last_error())
            self.close()
            raise error

    def close(self):
        for handle in (self.thread, self.process):
            if handle:
                self.api.CloseHandle(handle)

    def cpu_ms(self, read, handle):
        started, ended, kernel, user = (wintypes.FILETIME() for _ in range(4))
        if not read(handle, started, ended, kernel, user):
            raise ctypes.WinError(ctypes.get_last_error())
        return sum((t.dwHighDateTime << 32) + t.dwLowDateTime for t in (kernel, user)) / 10000

    def sample(self):
        return (time.time(), self.cpu_ms(self.api.GetThreadTimes, self.thread),
                self.cpu_ms(self.api.GetProcessTimes, self.process))


def next_session(directory, old):
    while True:
        for path in sorted(directory.glob("*.jsonl"), reverse=True):
            if path in old:
                continue
            with path.open("rb") as stream:
                raw = stream.readline()
            if raw.endswith(b"\n"):
                header = json.loads(raw)
                if header.get("stage") == "performance-start" and header.get("mainThreadId"):
                    return path, header
                old.add(path)
        time.sleep(.5)


def capture(path, header, output, interval):
    clock = CpuClock(header["processId"], header["mainThreadId"])
    base = datetime.fromisoformat(header["utc"].replace("Z", "+00:00")).timestamp() - header["realtime"]
    samples, stalls = [], []
    stem = output / path.stem
    try:
        with path.open("rb") as stream, stem.with_suffix(".cpu.csv").open("x", newline="") as raw:
            writer = csv.writer(raw)
            writer.writerow(("utc_epoch_s", "main_cpu_ms", "process_cpu_ms"))
            ended = False
            next_read = 0
            while not ended:
                if clock.api.WaitForSingleObject(clock.process, 0) != 0:
                    row = clock.sample()
                    samples.append(row)
                    writer.writerow(row)
                else:
                    ended = True
                if time.monotonic() >= next_read or ended:
                    raw.flush()
                    while True:
                        start = stream.tell()
                        line = stream.readline()
                        if not line.endswith(b"\n"):
                            stream.seek(start)
                            break
                        event = json.loads(line)
                        ended |= event.get("stage") == "performance-end"
                        for hitch in event.get("hitches") or ():
                            if (hitch.get("frameMs") or 0) >= 200 and not hitch.get("partial") and not hitch.get("durationMismatch"):
                                stalls.append(hitch)
                    next_read = time.monotonic() + 1
                if not ended:
                    time.sleep(interval)
    finally:
        clock.close()

    times = [r[0] for r in samples]
    with stem.with_suffix(".hitches.csv").open("x", newline="") as out:
        writer = csv.writer(out)
        writer.writerow(("frame", "game_ms", "comet_ms", "sample_span_ms", "main_cpu_ms", "process_cpu_ms"))
        for hitch in stalls:
            # Recorder stamps hitches with the sampled frame's starting realtime.
            left = base + hitch["realtime"]
            right = left + hitch["frameMs"] / 1000
            a = bisect.bisect_right(times, left) - 1
            b = bisect.bisect_left(times, right)
            covered = 0 <= a < b < len(times) and left-times[a] < .25 and times[b]-right < .25
            delta = [round((times[b]-times[a])*1000, 1),
                     round(samples[b][1]-samples[a][1], 1),
                     round(samples[b][2]-samples[a][2], 1)] if covered else ["", "", ""]
            writer.writerow((hitch["frame"], round(hitch["frameMs"], 2), round(hitch["cometMs"], 2), *delta))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("performance_directory", type=Path)
    parser.add_argument("output_directory", type=Path)
    args = parser.parse_args()
    args.output_directory.mkdir(exist_ok=True, parents=True)
    old = set(args.performance_directory.glob("*.jsonl"))
    print("Waiting for the next SAIN performance session", flush=True)
    path, header = next_session(args.performance_directory, old)
    print(path, flush=True)
    capture(path, header, args.output_directory, .05)
    print("Capture finished", flush=True)
