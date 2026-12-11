"""Run one Factory DEV Fika scenario with a guaranteed native PMC squad and restore the map."""
import json
import msvcrt
import shutil
import subprocess
from datetime import datetime
from pathlib import Path

lab = Path("C:/Games/SPT-Fika-DEV")
if json.loads((lab/"dev-lab.json").read_text())["port"] != 6979:
    raise RuntimeError("Not the isolated network lab")
relative = Path("SPT_Runtime/SPT_Data/configs/pmc.json")
target = lab/"Observer"/relative
if not target.resolve().is_relative_to((lab/"Observer").resolve()):
    raise RuntimeError("Database path is shared")
main = Path("C:/Games/SPT-4.1")/relative
if target.samefile(main):
    raise RuntimeError("Factory database is shared")
# Hold the lock across both the configuration change and restoration if runs overlap.
with (lab/"registry-fixture.lock").open("a+b") as lock:
    lock.seek(0)
    msvcrt.locking(lock.fileno(), msvcrt.LK_NBLCK, 1)
    backup=lab/"backups"/("registry-squad-"+datetime.now().strftime("%Y%m%d-%H%M%S"))/"pmc.json"
    backup.parent.mkdir(parents=True)
    shutil.copy2(target,backup)
    data=json.loads(target.read_text(encoding="utf-8-sig"))
    factory=lab/"Observer"/"SPT_Runtime/SPT_Data/database/locations/factory4_day/base.json"
    team=next(wave for wave in json.loads(factory.read_text(encoding="utf-8-sig"))["BossLocationSpawn"] if wave["BossName"]=="pmcUSEC")
    team.update(BossChance=100, BossEscortAmount="2", Time=-1, RandomTimeSpawn=False, IgnoreMaxBots=True)
    data["customPmcWaves"]["factory4_day"]=[team]
    temp=target.with_suffix(".dev-tmp")
    try:
        temp.write_text(json.dumps(data),encoding="utf-8");temp.replace(target)
        subprocess.run(["powershell","-NoProfile","-File",str(Path(__file__).with_name("Run-RegistryLab.ps1"))],check=True)
    finally:
        shutil.copy2(backup,temp)
        temp.replace(target)
        if target.read_bytes()!=backup.read_bytes():raise RuntimeError("Could not restore isolated Factory map")
