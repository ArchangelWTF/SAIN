using SAIN.SAINComponent.Classes.Tactics;

int checks = 0;
void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
    checks++;
}

var first = new DoorSupportOperation(30, 2);
var second = new DoorSupportOperation(40, 2);
var a = new DoorSupportOperation.Slot();
var b = new DoorSupportOperation.Slot();
var c = new DoorSupportOperation.Slot();
var moving = first.Offer(a, false, 1, 3);
var stationary = first.Offer(b, true, 1, 3);
Check(moving != null && stationary != null, "two distinct roles may be offered together");
Check(first.Offer(c, false, 2, 3) == null, "cannot offer one role twice");
Check(second.Offer(a, false, 2, 3) == null, "another operation cannot overwrite a pending recipient");
Check(moving.Accept(3.999f), "accept before expiry");
Check(!stationary.Accept(4), "cannot accept at expiry");
Check(second.Offer(a, false, 5, 3) == null, "an accepted role outlives its offer");
var replacement = second.Offer(b, true, 5, 3);
Check(replacement?.Accept(5) == true, "expired offers free recipient for a new operation");
stationary.Release();
Check(ReferenceEquals(b.Current, replacement), "late cleanup of old offer preserves newer ownership");
Check(moving.IsLive(29.999f) && !moving.IsLive(30), "fixed operation deadline");
var reused = second.Offer(a, false, 30, 3);
Check(reused?.Accept(31) == true, "a different operation may use a released actor");
moving.Release();
Check(reused.IsLive(32), "stale accepted reservation cannot release new one");
var onlyOne = new DoorSupportOperation(50, 1);
Check(onlyOne.Offer(c, true, 32, 3) == null, "single-support preset only uses the first role");
Check(onlyOne.Offer(c, false, 49.5f, 3)?.Accept(50) == false, "offers may not extend the operation");
replacement.Release();
Check(b.Current == null, "explicit release clears a recipient");
Check(first.Offer(c, true, 32, 3) == null, "an expired operation cannot recruit");
Check(first.Offer(c, false, 0, float.NaN) == null, "invalid offer length");
var positions = new DoorSupportOperation.Positions();
var origin = System.Numerics.Vector3.Zero;
Check(positions.Reserve(reused, origin, 32), "first point available");
var next = new DoorSupportOperation(60, 2).Offer(b, false, 32, 3);
Check(!positions.Reserve(next,new(1.499f,0,0),32), "adjacent leaders share the exclusion radius");
Check(positions.Reserve(next,new(1.5f,0,0),32), "exact radius is available");
reused.Release();
var later = new DoorSupportOperation(60, 2).Offer(new DoorSupportOperation.Slot(), false, 36, 3);
Check(positions.Reserve(later,origin,36), "released and expired slots are reusable");
Console.WriteLine($"{checks} D11 support reservation checks passed.");
