using SAIN.SAINComponent.Classes.Tactics;

int passed = 0;
void Require(bool condition, string name)
{
    if (!condition) throw new Exception(name);
    passed++;
}
foreach (bool moving in new[] { false, true })
foreach (float chance in new[] { 0f, 27.5f, 55f, 100f })
{
    bool camping = !moving;
    int real = 0;
    for (int i = 0; i < 1000; i++)
    {
        int rolls = 0;
        var choice = DoorClearChoice.Choose(true, chance, 3f, camping, moving, 0f, true, true, true,
            () => rolls++ == 0 ? i / 1000f : .9f, null);
        Require(choice.Fakes == (camping ? 2 : 0), "Calm contact permits two feints, movement prevents them");
        if (choice.Real) real++;
        Require(!DoorClearChoice.MayRelease(choice.Real, 0), "Live preset at zero before release, including after both feints");
        Require(DoorClearChoice.MayRelease(choice.Real, 55) == choice.Real, "An accepted plan remains available");
    }
    float grenadeWeight = chance == 0 ? 0 : chance / 55f + (camping ? 2.5f : 1f);
    float dashWeight = moving ? 3f : 1.5f;
    Require(Math.Abs(real - 1000 * grenadeWeight / (grenadeWeight + dashWeight)) <= 1f, "Personal weights remain proportional");
}
var operation = new DoorClearProjectile("actor", "item", 10f, 4f);
Require(!operation.Exploded("actor", 52, 10.1f), "Unassociated event");
Require(!operation.Thrown("another", "item", 52, 11), "Different actor");
Require(!operation.Thrown("actor", "different", 52, 11), "Different inventory item");
Require(operation.Thrown("actor", "item", 52, 11), "Matched native projectile");
Require(!operation.Thrown("actor", "item", 53, 12) && operation.Id == 52, "Duplicate registration");
Require(!operation.Exploded("actor", 53, 12f), "Different native projectile");
Require(!operation.Exploded("another", 52, 12f), "Different event owner");
Require(!operation.Ready(12.1f), "A removed Unity object cannot certify an explosion");
Require(operation.Exploded("actor", 52, 12.2f), "Matched game event");
Require(!operation.Exploded("actor", 52, 12.4f), "Duplicate cannot extend observation window");
Require(!operation.Ready(12.4f) && operation.Ready(12.51f), "Post-event pause");
operation = new("actor", "item", 504.936f, 3.5f);
Require(!operation.Ready(508.736f) && !operation.TimedOut(508.736f), "Late game spawn remains pending");
Require(operation.Thrown("actor", "item", 52, 508.845f) && !operation.Ready(509.699f), "Factory late-spawn regression");
Require(operation.Exploded("actor", 52, 512.450f) && operation.Ready(512.76f), "Resume after confirmed event");
operation = new("actor", "item", 10f, 4f);
Require(operation.TimedOut(18f) && !operation.Ready(18f), "Missing spawn cancels the attempt");
operation = new("actor", "item", 10f, 20f);
Require(operation.Thrown("actor", "item", 52, 15) && !operation.TimedOut(35f), "Native spawn anchors the long fuse");
Require(operation.TimedOut(36f) && !operation.Ready(36f), "Missing explosion cancels the attempt");
var manager = new BotGrenadeController();
var plan = new AIGreanageThrowData();
Require(DoorClearNativePlan.CanPrepare(manager, false) && manager.ReadyReads == 0,
    "A fresh EFT controller can prepare without any earlier plan.");
Require(DoorClearNativePlan.Install(manager, plan) && manager.ReadyReads == 1, "The new plan is installed before readiness is checked.");
manager.AIGreanageThrowData.ThrowComplete = true;
Require(DoorClearNativePlan.CanPrepare(manager, false) && DoorClearNativePlan.Install(manager, new()), "A completed previous plan does not block the next.");
Require(!DoorClearNativePlan.Install(manager, new() { ThrowComplete = true }), "An already-complete new plan cannot be submitted.");
manager.Accept = false;
int beforeRefusal = manager.ReadyReads;
Require(!DoorClearNativePlan.Install(manager, plan) && manager.ReadyReads == beforeRefusal, "A native refusal stops preparation immediately.");
manager.Accept = true; manager.Replace = true;
Require(!DoorClearNativePlan.Install(manager, new()), "A substituted plan cannot authorize this request.");
Require(!DoorClearNativePlan.CanPrepare(manager, true), "Occupied or transitioning hands remain a native veto.");
manager.ThrowindNow = true;
Require(!DoorClearNativePlan.CanPrepare(manager, false), "An existing throw retains ownership.");
manager.ThrowindNow = false; manager.HaveGrenade = false;
Require(!DoorClearNativePlan.CanPrepare(manager, false) && !DoorClearNativePlan.CanPrepare(null, false), "An empty or absent controller cannot prepare.");
Console.WriteLine($"{passed} D07/D08 native projectile checks passed");
