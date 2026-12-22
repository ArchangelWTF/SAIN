using SAIN.SAINComponent.Classes.WeaponFunction;
using static SAIN.SAINComponent.Classes.WeaponFunction.SingleShotAction;

int checks = 0;
void Expect(SingleShotAction expected, float remaining, bool fired = false, bool trigger = false, bool round = true, bool pending = false, bool leaving = false)
{
    var actual = SingleShotProgress.Decide(remaining, leaving, fired, trigger, round, pending);
    if (actual != expected)
        throw new Exception($"Expected {expected}, got {actual} at {remaining} s.");
    checks++;
}

foreach (float ordinary in new[] { float.NaN, float.NegativeInfinity, 1f, 0f, -.99f })
{
    Expect(Wait, ordinary);
    Expect(Wait, ordinary, fired: true);
    Expect(Wait, ordinary, trigger: true);
}
Expect(Wait, -1.2f);
Expect(Wait, -1.2f, trigger: true, round: false);
Expect(Wait, -1.2f, trigger: true, pending: true);
Expect(Wait, -10f, trigger: true, leaving: true);
Expect(Finish, -1f, fired: true);
Expect(Finish, -1f, fired: true, trigger: true);
Expect(Release, -1f, fired: true, pending: true);
Expect(Release, -1f, fired: true, trigger: true, pending: true);
Expect(FirePreparedRound, -1f, trigger: true);
Expect(Release, -2.5f);
Expect(Release, -3f, trigger: true, pending: true);
Expect(Release, -3f, trigger: true, round: false);
Console.WriteLine($"{checks} single-shot recovery checks passed.");
