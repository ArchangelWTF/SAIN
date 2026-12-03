using SAIN.SAINComponent.Classes.Tactics;

var item = new object();
var original = new object();
var other = new object();
var request = new DoorItemAnimation(item, original, 2.5f);
int passed = 0;
void Check(bool valid, string message)
{
    if (!valid) throw new Exception(message);
    passed++;
}

Check(request.BlocksUse(1, original, false), "The current draw still owns the original hands.");
Check(request.BlocksUse(1, null, false), "Empty hands during the requested transition remain reserved.");
Check(!request.BlocksUse(1, other, false), "A different item must remain available.");
Check(!request.BlocksUse(1, item, true), "Do not interrupt an independent use already in flight.");
Check(!request.CompleteCallback(new object(), item, true), "An obsolete callback cannot act on newer hands.");
Check(request.Pending(1), "An obsolete callback cannot complete the current action.");
Check(!request.Returned(1, original, true), "The original item can still be in hand while drawing.");
Check(request.CompleteCallback(request, item, true), "The matching native completion owns these hands.");
Check(!request.CompleteCallback(request, item, true), "Do not run a completion twice.");
Check(!request.Pending(1), "Native completion ends the pending draw.");
Check(request.BlocksUse(12, item, false), "A delayed put-away cannot release the still-held item.");
Check(!request.Returned(12, null, false), "Empty hands cannot confirm recovery.");
Check(!request.Returned(12, original, false), "A native item still changing cannot confirm recovery.");
Check(request.Returned(12, original, true), "Returning to the ready item releases the guard.");
Check(!request.BlocksUse(12, original, false), "Normal operations resume on the restored item.");
var clear = new DoorItemAnimation(item, original, 2.5f);
Check(!clear.FeintWeaponRestored(original, true, false), "The original firearm before a draw does not prove a completed feint.");
clear.RecordPutAway(item, false);
Check(!clear.FeintWeaponRestored(original, true, false), "A refused native put-away cannot confirm a feint.");
clear.RecordPutAway(other, true);
Check(!clear.FeintWeaponRestored(original, true, false), "An accepted operation on another item cannot confirm a feint.");
Check(clear.CompleteCallback(clear, item, true), "The room-clear callback reports the owned item.");
clear.RecordPutAway(item, true);
Check(!clear.FeintWeaponRestored(item, true, false) && !clear.FeintWeaponRestored(null, true, false), "An in-flight switch still needs the original firearm.");
Check(!clear.FeintWeaponRestored(other, true, false) && !clear.FeintWeaponRestored(original, false, false), "Another weapon or an unarmed controller is insufficient.");
Check(clear.FeintWeaponRestored(original, true, false), "The returned, armed original firearm confirms D05 and D07 during the selector's final animation.");
Check(!clear.FeintWeaponRestored(original, true, true), "The D13 interrupted feint still requires the ordinary fully ready selector.");
Check(!clear.Returned(4, original, false), "The door-interruption and ordinary ownership guard still require a fully ready selector.");
Check(!DoorItemAnimation.FeintRestoreExpired(3.19f, false) && DoorItemAnimation.FeintRestoreExpired(3.2f, false),
    "The ordinary feint restore timeout matches COMET's 3.2 second boundary.");
Check(!DoorItemAnimation.FeintRestoreExpired(3f, true) && DoorItemAnimation.FeintRestoreExpired(3.01f, true),
    "The interrupted feint retains its native recovery timeout.");
var timeout = new DoorItemAnimation(item, original, 2.5f);
Check(!timeout.BlocksUse(4, original, false), "A lost callback releases returned hands after the deadline.");
Check(timeout.Returned(4, original, true), "A confirmed native recovery retires the old identity.");
Check(!timeout.CompleteCallback(timeout, other, true), "An unrelated held item cannot be restored by a late draw.");
var recovery = new DoorRecoveryWindow(10f, 3f, .5f);
Check(!default(DoorRecoveryWindow).Open(0f), "A new episode starts inactive.");
Check(!recovery.Waiting(9f,false), "A clock rewind cancels a stale episode.");
Check(recovery.Waiting(10.49f,true), "Retain the native transition until it stabilizes.");
Check(!recovery.Waiting(10.5f,true), "Release exactly when the ready hands have stabilized.");
Check(recovery.Waiting(12.99f,false), "Empty or busy hands can continue until the deadline.");
Check(!recovery.Waiting(13f,false), "The bounded handoff expires even if the operation stalls.");
Check(DoorRecoveryWindow.PersonalCue(true,.5f,10f,.5f,10f), "Inclusive bounds on personal observations.");
Check(!DoorRecoveryWindow.PersonalCue(false,0f,0f,.5f,10f), "Squad reports cannot interrupt an owned animation.");
Check(!DoorRecoveryWindow.PersonalCue(true,-.1f,1f,.5f,10f), "Future-dated evidence is rejected.");
Check(!DoorRecoveryWindow.PersonalCue(true,float.NaN,1f,.5f,10f), "Invalid evidence age is rejected.");
Check(!DoorRecoveryWindow.PersonalCue(true,.51f,1f,.5f,10f), "Stale contact is rejected.");
Check(DoorRecoveryWindow.WithinPathLimit(5f,5f), "An exactly bounded route is allowed.");
Check(!DoorRecoveryWindow.WithinPathLimit(5.01f,5f), "A distant native destination must not take over.");
Check(!DoorRecoveryWindow.WithinPathLimit(float.NaN,5f), "Malformed path length is refused.");
Check(!DoorRecoveryWindow.WithinPathLimit(0,5f), "An empty path is not a valid native move.");
Console.WriteLine($"{passed} checks passed");
