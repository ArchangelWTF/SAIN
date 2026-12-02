# D15 native breach animation

Run `dotnet run --project Tests/Unit/NativeDoorEntry -c Release` from the SAIN checkout.
The executable compiles the production `DoorOpener.Entry.cs` against lightweight EFT and SAIN test doubles.

The manual path follower observes the moving bot's own EFT `BreachDoor` state. When SAIN is driving an eligible bot with a hostile contact, it yields movement and sprint requests through the subsequent native interaction and weapon recovery. The eight-second watchdog releases the path once per stalled animation. An ordinary open, a squadmate opening a door, or an earlier completed kick cannot arm another wait.

The evidence covers animation-state transitions, timeout/rearming, the feature toggle, authority, bot role, and hostile contact. The active role and authority services have their own integration tests. To exercise this guard in a live raid, capture the same bot entering `BreachDoor` while a SAIN manual path is active.

This is the animation/recovery portion of D15. The native SAIN branch at `BotPathDataManual.TickPath` checks the guard before transit recovery or the next interaction, even when EFT's `BotDoorOpener.TraverseDoorLink` initiated the kick. Choosing which door to force, reserving it, approaching the interaction point, confirming which bot broke the door, and issuing a checked crossing are separate portions of D15.

The tactical entry concept comes from R_F's zzap fork. The guard follows COMET's `Client/DoorEntryAdapter.cs` (`RefreshDoorEntry`) and `Shared/DoorEntry.cs` (`Tick`), at standalone reference `26cffd4`. Its native counterpart observes the EFT actor state directly.
