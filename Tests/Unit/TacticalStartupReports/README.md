# Tactical startup diagnostics (I01)

Run `dotnet run --project Tests/Unit/TacticalStartupReports -c Release -p:SptVersion=4.1.6` for the targeted SPT version. The suite deserializes a client report into the actual SPT route model, exercises the concurrent store and renders the Blazor panel. It checks all four provider states, separate launches and sessions, retry idempotency, expiry, capacity, HTML encoding, the missing-report message and the administrator policy.

## What changed when moving into SAIN

| Standalone COMET check | Native SAIN behavior |
| --- | --- |
| Pin the official SAIN and preset DLL hashes and reflect the decision signatures before registering COMET patches. | Native tactics compile alongside their SAIN callers. The client reports the loaded SAIN module ID and version. The migration harness compares installed hashes and the actual raid module ID. |
| Check the COMET Harmony manifest and state-slot owners while installing COMET hooks. Roll back those hooks if standalone startup fails. | The port uses native decision and action entry points. SAIN initializes its presets, core settings, role exclusions, client configuration, existing SAIN patches and BigBrain layers. It publishes provider readiness after these steps succeed. Compilation and native harnesses cover the replacement entry points. |
| Identify which mod owns a bot; validate or release a pending action. | The existing public `SAINExternal.GetTacticalProvider()` identifies the startup provider. Per-bot role, life state, Fika authority, ORBIT sleep and layer ownership are checked in raid. The decision/ownership suites and DEV raid observers test those checks separately. |
| Show the latest client startup diagnostics in the server UI. | The client posts once to `/sain/diagnostics/startup`. Server Settings exposes the latest 32 reports received in the preceding 24 hours. An administrator can refresh the list. Server restart clears the in-memory list. |

Each launch uses a new ID. The server associates it with the SPT session on the request and verifies that the profile exists. Reports from different sessions remain independent, including when a client reuses a launch ID. Two launches using the same profile also remain distinguishable. Further posts for one launch and session leave the original result intact. The UI shows the launch ID and hides session identifiers.

If the plugin initializes, the report distinguishes native tactics, standalone COMET and a failed optional integration. If startup stops earlier, it records the failed initialization step. A plugin that never loads or a report that cannot reach the server leaves the client without a report; the player can check its BepInEx log. The report describes startup only. Satellite, Raid Review and HORIZON each have their own replay/API acceptance tests.

To confirm end to end on a DEV installation, start the matching client and server, open **Server Settings → Client startup reports**, refresh, and match the launch ID and module with the client's `Server received startup report` line in BepInEx. The client writes this receipt only after the server echoes its launch ID. Start a second registered client and verify its report has a separate launch ID.

The DEV raid fixture records that same client's acknowledged report in the opening `raid.startupReceipt` field. The raid reader accepts I01 when the report has a nonempty launch ID, reports completed native startup and matches the loaded module in that raid, with at least one active, eligible bot. A missing receipt leaves the diagnosis unconfirmed even if bots are active.
