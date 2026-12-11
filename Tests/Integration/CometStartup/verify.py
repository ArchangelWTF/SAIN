"""Boot an isolated SPT server with the real release DLLs. No user data is copied."""
import argparse
import http.client
import json
import os
from pathlib import Path
import shutil
import socket
import ssl
import subprocess
import tempfile
import time


def verify(runtime, port, case, conflict):
    log = runtime.parent / f"{case}.log"
    executable = runtime / ("SPT.Server.exe" if os.name == "nt" else "SPT.Server.Linux")
    with log.open("wb") as stream, subprocess.Popen(
        [str(executable)], cwd=runtime, stdin=subprocess.DEVNULL, stdout=stream, stderr=subprocess.STDOUT,
        creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
    ) as process:
        try:
            deadline = time.monotonic() + 150
            while process.poll() is None and time.monotonic() < deadline:
                with socket.socket() as probe:
                    if probe.connect_ex(("127.0.0.1", port)) == 0:
                        if conflict:
                            raise AssertionError(f"{case}: server opened its port with COMET installed")
                        client = http.client.HTTPSConnection("127.0.0.1", port, timeout=5, context=ssl._create_unverified_context())
                        try:
                            client.request("GET", "/SAIN/css/sain.css")
                            response = client.getresponse()
                            if response.status == 200 and b".sain-" in response.read():
                                print(f"PASS {case}: SAIN served its WebUI stylesheet", flush=True)
                                return
                        finally:
                            client.close()
                time.sleep(0.25)

            output = log.read_text(encoding="utf-8", errors="replace")
            # The SPT console wraps messages and long paths at the terminal width.
            compact = "".join(output.split())
            if (conflict and process.poll() is not None and "[SAIN]Serverstartupblocked:" in compact
                    and conflict in compact and "thenrestartSPT" in compact):
                print(f"PASS {case}: actionable error and no listening port", flush=True)
                return
            raise AssertionError(f"{case}: unexpected startup result\n{output[-4500:]}")
        finally:
            if process.poll() is None:
                process.terminate()
                process.wait(timeout=15)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("runtime", type=Path, help="SPT_Runtime from a working installation")
    parser.add_argument("comet_server", type=Path, help="Comet.Server.dll")
    parser.add_argument("comet_client", type=Path, help="COMET.dll")
    args = parser.parse_args()
    package = Path(__file__).resolve().parents[3] / "Build/SPT_Runtime/user/mods/Solarint-SAIN-ServerMod"
    with tempfile.TemporaryDirectory(prefix="sain-comet-startup-") as temp:
        root = Path(temp)
        runtime = root / "SPT_Runtime"
        runtime.mkdir()
        for file in args.runtime.iterdir():
            if file.is_file():
                shutil.copy2(file, runtime)
        shutil.copytree(args.runtime / "SPT_Data", runtime / "SPT_Data")
        mods = runtime / "user/mods"
        shutil.copytree(package, mods / package.name)
        config_file = runtime / "SPT_Data/configs/http.json"
        config = json.loads(config_file.read_text(encoding="utf-8-sig"))
        with socket.socket() as reservation:
            reservation.bind(("127.0.0.1", 0))
            port = reservation.getsockname()[1]
        config.update(ip="127.0.0.1", backendIp="127.0.0.1", port=port, backendPort=port)
        config_file.write_text(json.dumps(config), encoding="utf-8")

        server_mod = mods / "RenamedCombatMod"
        server_mod.mkdir()
        shutil.copy2(args.comet_server, server_mod / "Comet.Server.dll")
        verify(runtime, port, "server-only", server_mod.name)

        plugins = root / "BepInEx/plugins/COMET"
        plugins.mkdir(parents=True)
        client = plugins / "COMET.dll"
        shutil.copy2(args.comet_client, client)
        verify(runtime, port, "both-installed", server_mod.name)

        server_mod.rename(runtime / "user/parked-comet")
        verify(runtime, port, "client-only", client.name)

        client.rename(client.with_suffix(".dll.bak"))
        verify(runtime, port, "standalone-removed-backups-present", None)


if __name__ == "__main__":
    main()
