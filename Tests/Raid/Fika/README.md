# Fika DEV replication checks

The local lab uses SPT 4.1.6, Fika Core 2.4.5, Fika Server 2.4.2 and Fika Headless 1.5.3. The two clients share the original EFT data directory through Windows junctions. Profiles, plugins and the backend belong to the lab. Its only server mods are Fika, ORBIT and SAIN. HORIZON is installed on the observer.

## Run a grouped Factory test

Build `NetworkTrial.csproj` in Release against the installed lab. On the prepared machine run these commands from this directory.

```powershell
dotnet build NetworkTrial.csproj -c Release
.\Start-DevLab.ps1
try {
    python -B ready.py
    if ($LASTEXITCODE) { throw 'Fika requester failed' }
    python -B run_cases.py
    if ($LASTEXITCODE) { throw 'Inspect the peer logs before retrying' }
} finally {
    .\Stop-DevLab.ps1
}
python -B verify_network.py C:\Games\SPT-Fika-DEV\session
```

The observer starts before the headless to accommodate Unity's single-instance check. Both processes use the local backend on port 6979. Evidence includes a timestamped JSONL log per process and the observer's JPEGs with their Unity frame indices and times. The next launch archives this session. Use `export_clip.py FRAME_DIRECTORY VIDEO.mp4` to encode the actual frame intervals. The brightness adjustment makes indoor Factory shots easier to read.

## What counts as evidence

* **C02 and C04.** The fixture triggers the same production correction and publication methods used by SAIN after a door decision. The independent client must receive and apply the packet and retain the new angle on the same physical leaf across several samples. The solo trials separately cover the stalled animation, the swing choice and recovery.
* **C06.** The headless uses SAIN's Fika recovery transport on an awake, living Fika bot. The observer must record the same bot near its old position before the correction and near its requested destination afterwards. The fixture selects a short route that passes the NavMesh check.
* **C09.** The fixture records the bot's concrete health controller. Stock Fika 2.4.5 implements downing and revival on the local human player's client health controller. This setup can verify a bot's identity and its replicated movement. It cannot provide an actual bot revival event. `RaidOwnership` covers replacement of an actor with the same profile and stale callbacks.

Run `python -B test_verify_network.py` to check that host-only changes, mismatched sessions or actors, and door receipts without a sustained physical change do not pass review.
