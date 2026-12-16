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
var groups = new DoorReservationGroups();
var teamOne = new object();
var teamTwo = new object();
var teamOneBoard = groups.For(teamOne);
var teamTwoBoard = groups.For(teamTwo);
Check(ReferenceEquals(teamOneBoard, groups.For(teamOne)));
Check(!ReferenceEquals(teamOneBoard, teamTwoBoard));
Check(teamOneBoard.TryAcquire(11, "first", 0, 10, 4, out var one));
Check(teamTwoBoard.TryAcquire(11, "second", 0, 10, 4, out var two));
Check(!groups.For(teamOne).TryAcquire(11, "same-team", 1, 10, 4, out _));
Check(!teamTwoBoard.Release(one) && !teamOneBoard.Release(two));
Check(teamOneBoard.Release(one) && teamTwoBoard.Current(11, 1) == two);
Check(new DoorReservationGroups().For(teamTwo).Current(11, 1) == null);
Console.WriteLine($"{checks} D14 reservation assertions passed.");
