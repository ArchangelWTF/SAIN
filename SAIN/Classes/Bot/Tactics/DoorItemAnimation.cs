namespace SAIN.SAINComponent.Classes.Tactics;

// A callback may arrive after an interruption, a second draw or a transfer of ownership.
internal sealed class DoorItemAnimation(object item, object originalHands, float deadline)
{
    private bool _callbackFinished;
    private bool _ownedPutAway;

    internal bool Pending(float now) => !_callbackFinished && now < deadline;
    internal bool InHands(object current) => ReferenceEquals(item, current);
    internal bool BlocksUse(float now, object current, bool alreadyUsing) =>
        !alreadyUsing && (InHands(current) || Pending(now) && (current == null || ReferenceEquals(current, originalHands)));

    internal bool Returned(float now, object current, bool ready) =>
        ready && current != null && !InHands(current) && (!Pending(now) || !ReferenceEquals(current, originalHands));

    internal void RecordPutAway(object observedHands, bool accepted)
    {
        if (accepted && InHands(observedHands)) _ownedPutAway = true;
    }

    // A native selector can still be finishing the accepted switch after the original
    // firearm has returned to the hands. Interrupted actions retain the full selector guard.
    internal bool FeintWeaponRestored(object current, bool armed, bool interrupted) =>
        !interrupted && _ownedPutAway && armed && originalHands != null && ReferenceEquals(current, originalHands);

    internal static bool FeintRestoreExpired(float elapsed, bool interrupted) => interrupted ? elapsed > 3f : elapsed >= 3.2f;

    internal bool CompleteCallback(object owner, object current, bool controllerMatches)
    {
        if (_callbackFinished || !ReferenceEquals(this, owner)) return false;
        _callbackFinished = true;
        return controllerMatches && InHands(current);
    }
}
