# Tactical Hard regression checks

The base SAIN preset and tactical difficulty are independent. Compare the effective decision made with tactical Hard selected. A legacy configuration key can survive a round trip through the settings file while the bot uses a native implementation with different timing.

| Area | Behavior to preserve |
|---|---|
| Door observation | Hold a jumping peek for 0.4 s at the opening. Start a step peek at 0.8 m where geometry permits and observe for 0.15–0.30 s after reaching it. Watch the doorway for 2 s after completing the run-by. Concurrent support reservations share a 1.5 m exclusion radius. |
| After contact | Arm after 1.5 s of combat. Use a 14 s ordinary window, extend for medical work or noise up to 60 s since combat. Top up below 70%, regroup beyond 25 m, watch for 3–6 s. Only consider inspecting the last contact between 4 and 40 m. Injury scales the personality chance by 0.2. A new sound cancels inspection. |
| Squad support | Cover a busy teammate for up to 12 s and allow 4 s before a new assignment. After a witnessed loss, a known contact up to 20 s old and 80 m away may trigger a response. An aggressive response lasts up to 15 s. Defensive angle candidates have a 35 m route limit. |
| Medical decisions | Every 0.5 s, rank available treatment against waiting. Footsteps within 30 m and less than 5 s old, a hit less than 2 s ago, and a hit less than 0.5 s ago for a stim change the scores. Health uses native injury categories. |
| Reload and sidearm | With less than 80% ammunition, a recently hidden contact under 25 m and less than 2 s old affects the reload score. A pistol drawn by the tactic can be put away when contact moves beyond 45 m. After a return, respect a 5 s delay before drawing the pistol again. |
| Equipment | Alongside inventory notifications, inspect slots, attachments and ammunition every 5 s. Sample the stale-reload watchdog every 0.5 s. Only clear a stale native reload flag after the separate stuck threshold. |

Five technical implementation differences are intentional:

- **GrenadeReaction.Refresh** reads enemy grenade danger during the native update. A bot can notice a change before COMET's next 0.1 s sample.
- **Handoff.ErrorRetry** previously guarded calls between the standalone mod and SAIN. Native tactical fault isolation owns failures in the integrated build.
- **Loadout.RefreshSeconds** reads equipment already available to the decision. Reintroducing the five-second tactical cache would make a just-swapped weapon stale.
- **MedicalPosture.Interval** reads the actual medical state when choosing posture, including when treatment ends between two ticks of the old 0.1 s timer.
- **ShotGeometry.CacheSeconds** checks the current line of fire on demand. A door or teammate can move during the old 0.3 s cache lifetime.

The historical 35% stimulant threshold is represented by the native BadlyInjured/Dying tags in both implementations. The trade's 3 s stall field never canceled a route in COMET. The maneuver's flanker-progress flag affected telemetry in the reachable donor branch. Adding an artificial 3 s interruption would change both behaviors.

Run `Tests/Verify.ps1` for the portable suites. For a differential check with the archived COMET server assembly, run:

```powershell
dotnet run --project Tests/Unit/HardParity -c Release "-p:CometReference=<absolute path to Comet.Server.dll>"
```

The differential check evaluates the production selectors against COMET's own Hard config and decision code. An actual Factory raid separately exercises the game adapters, equipment and movement.
