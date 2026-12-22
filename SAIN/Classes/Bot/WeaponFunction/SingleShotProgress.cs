namespace SAIN.SAINComponent.Classes.WeaponFunction;

internal enum SingleShotAction
{
    Wait,
    Finish,
    Release,
    FirePreparedRound,
}

internal static class SingleShotProgress
{
    // EFT counts down past zero until its fire and idle events have both arrived.
    // Use this clock rather than the age of an operation object, which EFT pools.
    internal static SingleShotAction Decide(
        float cooldown,
        bool readyToExit,
        bool fired,
        bool triggerRequested,
        bool hasRound,
        bool hasPendingAction
    )
    {
        if (readyToExit || !float.IsFinite(cooldown) || cooldown > -1f)
            return SingleShotAction.Wait;

        if (fired)
            return hasPendingAction ? SingleShotAction.Release : SingleShotAction.Finish;

        // A timeout alone must never fire a shot. Only a new approved trigger
        // request can use the round that EFT already took out of the weapon.
        if (triggerRequested && hasRound && !hasPendingAction)
            return SingleShotAction.FirePreparedRound;

        return cooldown <= -2.5f ? SingleShotAction.Release : SingleShotAction.Wait;
    }
}
