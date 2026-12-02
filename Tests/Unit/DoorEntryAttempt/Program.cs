using SAIN.SAINComponent.Classes.Mover;
using Stage = SAIN.SAINComponent.Classes.Mover.DoorEntryAttempt.Stage;

int passed = 0;
void Require(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    passed++;
}
DoorEntryAttempt Coming() => new(100, 3.5f);
var attempt = Coming();
Require(attempt.Phase == Stage.Approaching && attempt.Deadline == 114.5f, "Original deadline");
attempt.Breached(100);
Require(!attempt.OwnBreach, "Unsolicited breach event");
Require(attempt.Request(101) && !attempt.Request(101.1f), "One native request");
attempt.Opened(101.2f, true);
Require(attempt.Result == "entry-door-opened-by-other" && attempt.Phase == Stage.Ended, "Another actor opened");
attempt = Coming();
attempt.Request(100.2f);
attempt.Breached(100.5f);
Require(attempt.OwnBreach && attempt.Phase == Stage.Interacting, "Own native event");
attempt.Opened(100.8f, false);
attempt.Movement(101f, true, true);
Require(!attempt.Crossed, "Animation recovery required");
attempt.Opened(102f, true);
Require(attempt.Phase == Stage.Crossing, "Recovered hands permit crossing");
attempt.Opened(103f, true);
attempt.Movement(103f, false, true);
Require(attempt.Phase == Stage.Crossing && !attempt.Crossed, "Arrival before crossing");
attempt.Movement(104f, true, false);
Require(attempt.Crossed && attempt.Phase == Stage.Crossing, "Crossing alone");
attempt.Movement(105f, true, true);
Require(attempt.Phase == Stage.Completed && !attempt.Tick(106f), "Verified completion");
attempt = Coming();
Require(!attempt.Tick(103) && attempt.Result == "entry-approach-timeout", "Approach budget");
attempt = Coming(); attempt.Request(102);
Require(!attempt.Tick(110) && attempt.Result == "entry-native-interaction-timeout", "Animation watchdog");
attempt = Coming(); attempt.Request(102); attempt.Breached(102.3f); attempt.Opened(106, true); attempt.Opened(109, true);
Require(!attempt.Tick(109.5f) && attempt.Result == "entry-crossing-timeout", "Open observations cannot extend crossing");
attempt = Coming();
Require(!attempt.Tick(float.NaN) && attempt.Result == "entry-invalid-clock", "Invalid clock");
attempt = Coming();
Require(!attempt.Tick(99) && attempt.Result == "entry-invalid-clock", "Clock rollback");
attempt = Coming();
Require(!attempt.Tick(115) && attempt.Result == "entry-original-budget-ended", "Original hard limit");
Console.WriteLine($"{passed} D15 observation assertions passed");
