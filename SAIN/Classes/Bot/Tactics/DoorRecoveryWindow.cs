namespace SAIN.SAINComponent.Classes.Tactics;

internal readonly struct DoorRecoveryWindow(float start, float duration, float stabilization)
{
    internal bool Open(float now)
    {
        return now >= start && now - start < duration;
    }

    internal bool Waiting(float now, bool handsReady)
    {
        return Open(now) && (!handsReady || now - start < stabilization);
    }

    internal static bool PersonalCue(bool personal, float age, float distance, float maxAge, float maxDistance)
    {
        return personal && age >= 0f && age <= maxAge && distance >= 0f && distance <= maxDistance;
    }

    internal static bool WithinPathLimit(float distance, float maximum)
    {
        return float.IsFinite(distance) && distance > 0f && distance <= maximum;
    }
}
