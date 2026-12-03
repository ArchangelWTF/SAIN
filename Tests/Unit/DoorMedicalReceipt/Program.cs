using SAIN.SAINComponent.Classes.Tactics;

int checks = 0;
void Require(bool ok, string detail)
{
    if (!ok) throw new Exception(detail);
    checks++;
}
var use = new DoorMedicalReceipt(10f);
Require(use.RestoreDelay(4f,30f,20f,10f,true,false) == null, "Untouched native timer");
use.StopRequested = true;
Require(use.RestoreDelay(4f,30f,20f,10f,true,false) == 20.5f, "Owned cancel delay");
Require(use.RestoreDelay(26f,30f,20f,10f,true,false) == 26f, "Previously active delay preserved");
Require(use.RestoreDelay(4f,31f,20f,10f,true,false) == null, "Foreign delay preserved");
Require(use.RestoreDelay(4f,30f,20f,10f,false,false) == null, "Foreign use preserved");
Require(use.RestoreDelay(4f,30f,20f,10f,true,true) == null, "Real treatment takes priority");
Require(use.RestoreDelay(float.NaN,30f,20f,10f,true,false) == null, "Unknown timer");
use.CallbackFinished = true;
Require(!use.Consumed && use.RestoreDelay(4f,30f,20f,10f,true,false) == null, "Callback can follow cancellation");
Require(use.RestoreDelay(4f,30f,20f,10f,true,false,true) == 20.5f, "Matched terminal callback timer");
use.HandedOff = true;
Require(use.RestoreDelay(4f,30f,20f,10f,true,false,true) == null, "Foreign ownership cannot be regained");
use = new(10f) { StopRequested = true };
foreach (float? missing in new float?[] { null, float.NaN, -4f, 9.9999f }) use.Observe(missing,false);
Require(!use.Consumed, "Missing or unchanged resource");
use.Observe(9.5f,false);
Require(use.Consumed && use.RestoreDelay(4f,30f,20f,10f,true,false) == null, "Consumed native resource preserves delay");
use.Observe(10f,false);
Require(use.Consumed, "Observed consumption persists");
use = new(null);
use.Observe(null,true);
Require(use.Consumed, "Native remove confirms a consumed item without resource data");
Require(use.YieldToNativeTreatment(false), "A spent item must finish under EFT ownership");
use = new(25);
Require(!use.YieldToNativeTreatment(false), "A reversible use with no medical need can be cancelled");
Require(use.YieldToNativeTreatment(true) && !use.StopRequested, "An urgent need yields the item before cancellation");
Require(use.YieldToNativeTreatment(false), "A late callback cannot retake the native item after the urgency clears");
Console.WriteLine($"{checks} D06 callback and resource checks passed");
