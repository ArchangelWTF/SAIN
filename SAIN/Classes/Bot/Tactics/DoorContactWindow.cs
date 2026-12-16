using System;

namespace SAIN.SAINComponent.Classes.Tactics;

internal static class DoorContactWindow
{
    internal static bool IsCurrent(float age, bool searching, bool resuming, float approachLimit, float searchLimit, float resumeLimit)
    {
        float limit =
            resuming ? Math.Max(approachLimit, resumeLimit)
            : searching ? searchLimit
            : approachLimit;
        return age >= 0f && age <= limit && !float.IsInfinity(age);
    }

    internal static bool CanResume(bool enabled, string expectedEnemy, string currentEnemy, float expires, float now)
    {
        return enabled && now < expires && !string.IsNullOrEmpty(expectedEnemy) && expectedEnemy == currentEnemy;
    }
}
