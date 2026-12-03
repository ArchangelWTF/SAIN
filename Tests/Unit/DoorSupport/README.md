# Door support reservations

Run `dotnet run --project Tests/Unit/DoorSupport -c Release` from the SAIN checkout. The suite exercises concurrent offers, two distinct support slots, acceptance at the timeout boundary, fixed operation deadlines, replacement of expired owners and delayed release of an older reservation.

To confirm the two squad members reached their assigned positions, use the [door raid reader](../../Raid/DoorTactics/README.md) with a raid captured by the DEV fixture.
