# Fika DEV replication checks

The local lab uses SPT 4.1.6, Fika Core 2.4.5, Fika Server 2.4.2 and Fika Headless 1.5.3. The two clients share the original EFT data directory through Windows junctions. Profiles, plugins and the backend belong to the lab. Its only server mods are Fika, ORBIT and SAIN. HORIZON is installed on the observer.

## Run a grouped Factory test

Install the same release of SAIN on the observer and headless. Remove any old `SAIN.Fika.Doors.dll`. The trial checks that the embedded assembly owns both the door and movement callbacks and records its module ID on each peer.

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

## Late join, concurrent door use and remote combat

Build the fixture, then run `python -B prepare_registry.py` from this directory. The launcher backs up the isolated server's PMC configuration, adds a Factory squad for the run, and restores the original file on exit. The ordinary Fika tests remain available through `run_cases.py`.

The remote DEV player fires a real shot. The headless log must attribute the contact to that human, associate a request and the released projectile with the same item, and record a second squad member holding position. The observer separately checks a door opened before it joined, a subsequent correction cancelled by the player's close, and a bot displacement. Inspect both logs with `python -B verify_registry.py C:/Games/SPT-Fika-DEV/session`. Each video frame carries its capture time so evidence can be cut around the actual release.

For the camera run the DEV fixture supplies the same carried frag used in the reference raid. Once the observer is filming, it can supply a throw arc evaluated by EFT to SAIN after an attributed hit. The production request and the projectile acknowledgement must still occur. These preparations appear as `dev-native-arc` in the headless trace.
