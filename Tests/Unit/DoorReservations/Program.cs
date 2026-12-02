using SAIN.SAINComponent.Classes.Tactics;

var raid = new DoorReservations();
int checks = 0;
void Check(bool ok)
{
    if (!ok) throw new Exception($"Reservation check {checks + 1} failed.");
    checks++;
}

Check(raid.TryAcquire(3, "lead", 0, 10, 4, out var first));
Check(!raid.TryAcquire(3, "mate", 1, 10, 4, out _));
Check(raid.TryAcquire(4, "mate", 1, 10, 4, out _));
Check(raid.Renew(first, 3, 4) && first.Until == 7);
Check(raid.Renew(first, 6, 8) && first.Until == 10);
Check(!raid.Renew(first, 10, 4));
Check(raid.Current(3, 10) == null);
Check(raid.TryAcquire(3, "lead", 10, 20, 4, out var second));
Check(!raid.Release(first));
Check(!raid.Renew(first, 11, 4));
Check(raid.Current(3, 12) == second);
Check(raid.Release(second));
Check(!raid.Release(second));
Check(!raid.TryAcquire(3, "test", 0, 1, float.NaN, out _));
Check(!raid.TryAcquire(3, "test", 0, float.NaN, 1, out _));
Check(!raid.TryAcquire(3, "test", 1, 1, 1, out _));
var nextRaid = new DoorReservations();
Check(raid.TryAcquire(5, "old", 2, 20, 4, out var old));
Check(nextRaid.TryAcquire(5, "new", 0, 10, 4, out var fresh));
Check(!nextRaid.Release(old) && nextRaid.Current(5, 1) == fresh);
Console.WriteLine($"{checks} D14 reservation assertions passed.");
