# Native door display

Run `dotnet run --project Tests/Unit/DoorTacticDisplay -c Release` from the repository root.

The test calls the production interop method with controlled bot and action state. It checks every native plan/step name, the difference between selecting and executing a jump or door breach, loss of ownership, and allocations after warm-up. The companion `DoorEntryAttempt` suite exercises the native entry phase transitions.
