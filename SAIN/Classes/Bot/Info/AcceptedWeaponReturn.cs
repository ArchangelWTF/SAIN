namespace SAIN.SAINComponent.Classes.Info;

internal enum ReturnObservation
{
    Pending,
    Ready,
    Superseded,
}

internal static class AcceptedWeaponReturn
{
    // An accepted EFT slot change can finish after a sprint or another hands animation.
    // Only the native refusal callback, a replaced slot, or a confirmed hand change ends it.
    internal static ReturnObservation Observe(bool targetInHands, bool handsReady, bool thirdWeaponInHands, bool stillEquipped)
    {
        if (targetInHands && handsReady)
        {
            return ReturnObservation.Ready;
        }

        if (!stillEquipped || thirdWeaponInHands && handsReady)
        {
            return ReturnObservation.Superseded;
        }

        return ReturnObservation.Pending;
    }
}
