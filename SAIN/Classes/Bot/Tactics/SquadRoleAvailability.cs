namespace SAIN.SAINComponent.Classes.Tactics;

internal static class SquadRoleAvailability
{
    internal static bool CanJoinManeuver(bool active, float cooldownUntil, float now, bool underFire, bool selfAction)
        => !active && now >= cooldownUntil && !underFire && !selfAction;
}
