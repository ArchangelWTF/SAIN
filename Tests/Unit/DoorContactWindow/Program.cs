using SAIN.SAINComponent.Classes.Tactics;

int checks = 0;
void Require(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException(name);
    checks++;
}

bool Eligible(float age, bool search = false, bool resume = false, float resumeLimit = 45f) =>
    DoorContactWindow.IsCurrent(age, search, resume, 60f, 120f, resumeLimit);

Require(Eligible(0f, search: true), "Fresh search contacts use the search action");
Require(Eligible(60f) && !Eligible(60.01f), "Approach lifetime includes its upper bound");
Require(Eligible(60.01f, search: true) && Eligible(120f, search: true), "Search has its own lifetime");
Require(!Eligible(120.01f, search: true), "Stale search contacts expire");
Require(Eligible(60f, resume: true) && !Eligible(60.01f, resume: true), "Resuming preserves the longer approach lifetime");
Require(Eligible(75f, resume: true, resumeLimit: 75f), "An extended resume window applies to the contact");
Require(!Eligible(80f, search: true, resume: true), "Search cannot extend an interrupted session");
foreach (float invalid in new[] { -1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
    Require(!Eligible(invalid, search: true), "Invalid contact ages fail closed");

bool Resume(bool enabled, string expected, string actual, float now) =>
    DoorContactWindow.CanResume(enabled, expected, actual, 123f, now);
Require(Resume(true, "first", "first", 122.999f), "The original contact may resume before expiry");
Require(!Resume(true, "first", "first", 123f), "An expired interruption cannot resume");
Require(!Resume(false, "first", "first", 122f), "Resume can be disabled");
Require(!Resume(true, "first", "new", 122f), "A different contact cannot inherit a session");
Require(!Resume(true, null, null, 122f) && !Resume(true, "", "", 122f), "Unknown identities cannot resume");
Console.WriteLine($"{checks} D07/D08/D12 contact window checks passed.");
