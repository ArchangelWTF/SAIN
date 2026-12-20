using System;
using SAIN.SAINComponent.Classes.Tactics;

var cases = new (bool Enabled, string Current, bool Visible, string Expected)[]
{
    (true, "contact", false, null),
    (true, "contact", true, "enemySpotted"),
    (true, "other", true, "goalEnemyChanged"),
    (true, "other", false, "goalEnemyChanged"),
    (true, null, false, "goalEnemyChanged"),
    (false, "contact", true, "disabled")
};
foreach (var entry in cases)
{
    var reason = SquadApproachEnd.ForContact(entry.Enabled, "contact", entry.Current, entry.Visible);
    if (reason != entry.Expected)
        throw new Exception($"Contact {entry.Current} visible {entry.Visible}: expected {entry.Expected}, got {reason}");
}
Console.WriteLine($"{cases.Length} squad approach outcomes passed.");
var roles = new (bool Active, float Until, bool UnderFire, bool Self, bool Available)[]
{
    (true, 0, false, false, false), (false, 10.1f, false, false, false),
    (false, 10, true, false, true), (false, 10, false, true, false),
    (false, 10, false, false, true), (false, 9.9f, false, false, true)
};
foreach (var role in roles)
    if (SquadRoleAvailability.CanJoinManeuver(role.Active, role.Until, 10, role.Self) != role.Available)
        throw new Exception($"Incorrect squad role reservation for {role}");
Console.WriteLine($"{roles.Length} maneuver role reservations passed.");

var moving = new ApproachProgress();
var stalled = new ApproachProgress();
var pacing = new ApproachProgress();
var stale = new ApproachProgress();
for (int i = 0; i <= 20; i++)
{
    if (moving.Expired(i, 30 - i, true)) throw new Exception("Advancing before hard deadline");
    if (stalled.Expired(i, i < 10 ? 22 - i : 12, true) != (i > 12)) throw new Exception("Stalled advance");
    if (pacing.Expired(i, i % 2 == 0 ? 12 : 14, true) != (i > 12)) throw new Exception("Pacing around one waypoint");
    if (stale.Expired(i, 30 - i, false) != (i > 12)) throw new Exception("Stale contact or back door");
}
if (!moving.Expired(20.1f, 9.5f, true)) throw new Exception("Absolute timeout");
var paused = new ApproachProgress();
paused.Expired(0, 25f, true);
if (paused.Expired(12.1f, 7.5f, true) || !paused.Expired(14.2f, 7.5f, true)) throw new Exception("Late stall");
// Customs, 20 December: the two timed-out crossfire walks were still closing on the assigned angle.
foreach (float[] distances in new[] {
    new[] { 29.2f, 27.9f, 26.7f, 25.3f, 23.1f, 21f, 18.9f },
    new[] { 21f, 18.7f, 16.8f, 15.3f, 13.5f, 11.1f, 7.5f } })
{
    var replay = new ApproachProgress();
    for (int i = 0; i < distances.Length; i++)
        if (replay.Expired(i * 2f, distances[i], true)) throw new Exception("Early Customs timeout");
    if (replay.Expired(12.1f, distances[^1], true)) throw new Exception("Active Customs walk timed out");
}
Console.WriteLine("Crossfire progress and bounded timeout cases passed.");
