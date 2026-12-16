namespace SAIN.SAINComponent.Classes.Tactics;

internal static class DoorClearNativePlan
{
    internal static bool CanPrepare(BotGrenadeController manager, bool handsBusy)
    {
        return manager != null && !handsBusy && !manager.ThrowindNow && manager.HaveGrenade;
    }

    // EFT computes ReadyToThrow from the plan currently installed in this controller.
    // A previous plan's readiness cannot say whether the new one will be accepted.
    internal static bool Install(BotGrenadeController manager, AIGreanageThrowData requested)
    {
        return manager.SetThrowData(requested) && ReferenceEquals(manager.AIGreanageThrowData, requested) && manager.ReadyToThrow;
    }
}
