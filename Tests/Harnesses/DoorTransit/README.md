# Door transit on an active path

Run `dotnet run --project Tests/Harnesses/DoorTransit -c Release` from the repository root.

The harness exercises the production route geometry, obstruction timer, shared work budget, native selection and movement restrictions using controlled link data, time and physics observations. It covers normal and Waypoints door geometry, invalid floors, open leaves, another actor's interaction, slot/cooldown checks, path and ownership changes, recovery, replanning and an observed crossing. A live Factory trial independently observes the bot, door and animation.

The traversal and native fallback are derived from R_F's zzap fork (`fbb86b83`). The route geometry, bounded observations, failover checks and movement ownership were adapted from COMET's `DoorTransit.cs`, `DoorTransitAdapter.cs` and `DoorGeometryAdapter.cs` at `26cffd4`. SAIN applies the speed limit when consuming a movement command, so the latest requested speed is available as soon as the restriction ends.

For native EFT and Waypoints links, `Open1` and `Open2` span the shut leaf. EFT's `BotDoorOpener` uses `SegmentOpen` and `MidOpen` to open a shut door. `NavMeshDoorLink.TryCreateCrave` creates the closed carving obstacle from those same endpoints. Waypoints fills `Open2` using `GetAngle(Shut)` when creating a link. The harness gives each link a 90-degree swing and runs paths that separately intersect the doorway and the swung leaf. It also checks the real `DoorDataStruct` range at both midpoints. During C01, opening uses `MidOpen` and closing uses `MidClose`.

If the current voxel contains a door whose frame cannot be decoded, SAIN can still interact when its ordinary door raycast hits that door. C01 still filters measured off-route doors in the same voxel. The harness runs the production `SelectDoor` entry point against hits and misses and exercises duplicate links, another actor's ownership and the interaction cooldown. Only measured C01 actions count toward the Factory verdict.
