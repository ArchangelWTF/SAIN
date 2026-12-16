"""Prepare isolated Fika clients for a local SPT 4.1 test installation on Windows."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import secrets
import shutil
import subprocess
from zipfile import ZipFile


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def save(path, value):
    path.write_text(json.dumps(value, indent=2) + "\n", encoding="utf-8")


def copy(source, destination):
    destination.parent.mkdir(exist_ok=True, parents=True)
    if source.is_dir():
        shutil.copytree(source, destination, dirs_exist_ok=True,
                        ignore=shutil.ignore_patterns("*.pdb", "*.bak", "*.tmp", "*.TMP", "*.previous-*", "debug-cache"))
    else:
        shutil.copy2(source, destination)


def game_data_link(source, destination):
    if destination.exists():
        if not destination.samefile(source):
            raise ValueError(f"Unexpected game data at {destination}")
        return
    subprocess.run(["powershell", "-NoProfile", "-NonInteractive", "-Command",
                    "$ErrorActionPreference='Stop'; New-Item -ItemType Junction -Path $env:FIKA_LINK -Target $env:FIKA_DATA | Out-Null"],
                   env=dict(os.environ, FIKA_LINK=str(destination), FIKA_DATA=str(source)), check=True)
    if not destination.samefile(source):
        raise RuntimeError(f"Game data link was not created: {destination}")


def copy_dev_profile(source_profile, destination, database):
    profile = load(source_profile)
    items = load(database/"templates/items.json")
    for character in profile["characters"].values():
        if not character:
            continue
        skills = character["Skills"]["Common"]
        character["Skills"]["Common"] = [s for s in skills if s["Id"] != "Hacking"]
        inventory = character["Inventory"]
        carried = inventory["items"]
        removed = {i["_id"] for i in carried if i["_tpl"] not in items}
        while True:
            children = {i["_id"] for i in carried if i.get("parentId") in removed} - removed
            if not children:
                break
            removed.update(children)
        inventory["items"] = [i for i in carried if i["_id"] not in removed]
        inventory["fastPanel"] = {k:v for k,v in inventory.get("fastPanel", {}).items() if v not in removed}
    destination.parent.mkdir(exist_ok=True, parents=True)
    save(destination, profile)


def prepare(source, lab, candidate_file, archive, dev_id, port):
    candidate = load(candidate_file)
    if any(Path(candidate["build"]).glob("SAIN.Fika*.dll")):
        raise ValueError("Build SAIN with the embedded Fika integration")
    if hashlib.sha256((Path(candidate["build"]) / "SAIN.dll").read_bytes()).hexdigest() != candidate["sha"]:
        raise ValueError("SAIN candidate hash mismatch")
    if hashlib.sha256(archive.read_bytes()).hexdigest() != "b6887b86d9e6609a2b84fae529c9f960e5a833e97af0081885b0758f89b8d971":
        raise ValueError("Fika Headless 1.5.3 release hash mismatch")
    if lab == source or lab.is_relative_to(source) or source.is_relative_to(lab):
        raise ValueError("Use a separate lab directory")
    marker = lab / "dev-lab.json"
    if lab.exists() and any(lab.iterdir()) and not marker.exists():
        raise ValueError("Destination already contains files")
    lab.mkdir(parents=True, exist_ok=True)
    if not marker.exists():
        save(marker, {"source":str(source), "profile":"DEV", "port":port})
    elif load(marker) != {"source":str(source), "profile":"DEV", "port":port}:
        raise ValueError("Existing lab configuration differs")
    runtime = source / "SPT_Runtime"
    source_profile = runtime / "user/profiles" / (dev_id + ".json")
    if load(source_profile)["characters"]["pmc"]["Info"]["Nickname"] != "DEV":
        raise ValueError("Expected the DEV profile")
    parked = source / "Mode-Fika/disabled"
    for role in ("Observer", "Headless"):
        dest = lab / role
        dest.mkdir(exist_ok=True)
        game_data_link(source / "EscapeFromTarkov_Data", dest / "EscapeFromTarkov_Data")
        for item in ("EscapeFromTarkov.exe", "UnityPlayer.dll", "MonoBleedingEdge", "NLog", "winhttp.dll",
                     "doorstop_config.ini", ".doorstop_version", "BepInEx/core", "BepInEx/config/BepInEx.cfg", "BepInEx/patchers/spt-prepatch.dll",
                     "BepInEx/patchers/FixPluginTypesSerialization.dll", "BepInEx/plugins/spt",
                     "BepInEx/plugins/ORBIT", "BepInEx/plugins/DrakiaXYZ-BigBrain.dll", "BepInEx/plugins/DrakiaXYZ-Waypoints",
                     "SPT_Runtime/SPT_Data/Launcher/Patches"):
            copy(source/item, dest/item)
        for license_file in (source/"BepInEx/plugins/Fika").glob("LICENSE*.md"):
            copy(license_file, dest/"BepInEx/plugins/Fika"/license_file.name)
        copy(parked/"BepInEx/plugins/Fika/Fika.Core.dll", dest/"BepInEx/plugins/Fika/Fika.Core.dll")
        legacy = dest/"BepInEx/plugins/SAIN/SAIN.Fika.Doors.dll"
        if legacy.is_file():
            backup = lab/"old-plugins"/role/hashlib.sha256(legacy.read_bytes()).hexdigest()
            backup.mkdir(parents=True, exist_ok=True)
            legacy.replace(backup/legacy.name)
        copy(Path(candidate["build"]), dest/"BepInEx/plugins/SAIN")

        cfg = dest/"BepInEx/config/com.fika.core.cfg"
        cfg.parent.mkdir(exist_ok=True, parents=True)
        cfg.write_text("[Network]\nForce IP = 127.0.0.1\nUDP Port = 25579\nUse Port Mapping = false\nUse NAT Punching = false\n", encoding="utf-8")
        if role == "Observer":
            copy(source/"BepInEx/plugins/HORIZON", dest/"BepInEx/plugins/HORIZON")
        else:
            with ZipFile(archive) as package:
                for name in ("BepInEx/plugins/Fika/Fika.Headless.dll", "BepInEx/plugins/Fika/LICENSE-HEADLESS.md"):
                    (dest/name).write_bytes(package.read(name))

    server = lab/"Observer/SPT_Runtime"
    for item in runtime.iterdir():
        if item.is_file() and not item.name.endswith(".Linux"):
            copy(item, server/item.name)
    copy(runtime/"SPT_Data", server/"SPT_Data")
    mods = server/"user/mods"
    copy(runtime/"user/mods/ORBIT", mods/"ORBIT")
    copy(Path(candidate["serverBuild"]), mods/"Solarint-SAIN-ServerMod")
    copy(parked/"SPT_Runtime/user/mods/fika-server", mods/"fika-server")
    profile = server/"user/profiles"/source_profile.name
    if not profile.exists() or profile.read_bytes() == source_profile.read_bytes():
        copy_dev_profile(source_profile, profile, server/"SPT_Data/database")
    fika_path = mods/"fika-server/assets/configs/fika.jsonc"
    fika = load(fika_path)
    server_http = dict(ip="127.0.0.1", backendIp="127.0.0.1", port=port, backendPort=port)
    fika["server"]["SPT"]["http"].update(server_http)
    fika["server"]["apiKey"] = secrets.token_urlsafe(32)
    fika["headless"]["scripts"]["forceIp"] = f"https://127.0.0.1:{port}"
    fika["headless"]["restartAfterAmountOfRaids"] = 0
    fika["client"]["reviveConfig"]["enabled"] = True
    fika["natPunchServer"]["enable"] = False
    save(fika_path, fika)
    http_path = server/"SPT_Data/configs/http.json"
    http = load(http_path)
    http.update(server_http)
    save(http_path, http)
    core_path = server/"SPT_Data/configs/core.json"
    core = load(core_path)
    core["fixes"].update(removeModItemsFromProfile=True, removeInvalidTradersFromProfile=True)
    save(core_path, core)
    for role in ("Observer", "Headless"):
        dll = lab/role/"BepInEx/plugins/SAIN/SAIN.dll"
        assert hashlib.sha256(dll.read_bytes()).hexdigest() == candidate["sha"]
    print(f"Installed both roles and isolated backend at {lab}. Port {port}, candidate {candidate['commit'][:8]}.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("source", "lab", "candidate", "archive"):
        parser.add_argument(name, type=Path)
    parser.add_argument("--dev-id", required=True)
    parser.add_argument("--port", type=int, default=6979)
    args = parser.parse_args()
    prepare(args.source.resolve(), args.lab.resolve(), args.candidate, args.archive, args.dev_id, args.port)
