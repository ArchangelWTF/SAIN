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
    (false, 10, true, false, false), (false, 10, false, true, false),
    (false, 10, false, false, true), (false, 9.9f, false, false, true)
};
foreach (var role in roles)
    if (SquadRoleAvailability.CanJoinManeuver(role.Active, role.Until, 10, role.UnderFire, role.Self) != role.Available)
        throw new Exception($"Incorrect squad role reservation for {role}");
Console.WriteLine($"{roles.Length} maneuver role reservations passed.");
